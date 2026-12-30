using System.Collections.Concurrent;
using System.Net;
using AFMDataClient.Core;
using AFMReforge.Adapter.AFM;
using AFMReforge.Core;
using Albion.Network;
using AlbionDataAvalonia.Network.Models;
using AlbionDataAvalonia.ReferenceData;
using PacketDotNet;
using PhotonPackageParser;
using SharpPcap;

namespace AFMReforge.App;

/// <summary>
/// Owns the AFM Core lifecycle and the native packet-capture devices.
/// Only real packets reaching the production receiver can create observations.
/// </summary>
public sealed class AfmRuntimeHostedService : IHostedService, IDisposable
{
    private readonly AfmMarketAdapter _adapter;
    private readonly MarketProcessing _processing;
    private readonly RuntimeDiagnosticsState _diagnostics;
    private readonly ConcurrentDictionary<ILiveDevice, IPhotonReceiver> _probes = new();
    private readonly List<ILiveDevice> _devices = [];
    private readonly object _deviceGate = new();

    private HttpClient? _referenceClient;
    private HttpClient? _publicClient;
    private HttpClient? _afmClient;
    private HttpClient? _backendClient;
    private ClientCore? _core;
    private IPhotonReceiver? _receiver;
    private ILiveDevice? _selectedDevice;
    private int _captureEventObserved;
    private CancellationTokenSource? _lifetimeCancellation;
    private Task? _runtimeStartupTask;
    private bool _disposed;
    private readonly SettingsStore _settings;
    private readonly SemaphoreSlim _captureSwitch = new(1, 1);

    public AfmRuntimeHostedService(
        AfmMarketAdapter adapter,
        MarketProcessing processing,
        RuntimeDiagnosticsState diagnostics,
        SettingsStore settings)
    {
        _settings = settings;
        _settings.Changed += OnSettingsChanged;
        _adapter = adapter;
        _processing = processing;
        _diagnostics = diagnostics;
        _adapter.MarketResponseObserved += OnMarketResponseObserved;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _lifetimeCancellation = new CancellationTokenSource();
        _runtimeStartupTask = InitializeRuntimeAsync(_lifetimeCancellation.Token);
        return Task.CompletedTask;
    }

    private async Task InitializeRuntimeAsync(CancellationToken cancellationToken)
    {
        try
        {
            _referenceClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _publicClient = new HttpClient(new BlockedUploadHandler());
            _afmClient = new HttpClient(new BlockedUploadHandler());
            _backendClient = new HttpClient(new BlockedUploadHandler());

            var referenceDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AFMReforge",
                "reference-data");
            ReferenceDataLoader.ConfigureShared(_referenceClient, referenceDirectory);

            var options = new ClientCoreOptions
            {
                PrivateMarketOrders = false,
                ContributeToPublic = false,
                ShareWithFriends = false,
                StorageDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AFMReforge",
                    "afm-core")
            };

            _core = new ClientCoreBuilder(
                    options,
                    new AnonymousUploadAuthSession(),
                    _publicClient,
                    _afmClient,
                    _backendClient)
                .WithMarketOrders(loadouts: true)
                .Build();

            await _core.InitializeAsync().WaitAsync(cancellationToken);
            _diagnostics.MarkAfmCoreInitialized();

            _receiver = _adapter.BuildConfiguredReceiver(_core);
            await ApplyCaptureSettingAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host shutdown interrupted initialization; this is not a runtime failure.
        }
        catch (Exception exception)
        {
            var snapshot = _diagnostics.Snapshot();
            var failedGate = snapshot.Gates.FirstOrDefault(gate => gate.Status == "FAIL")?.Gate;
            if (failedGate is null)
            {
                var gate = _receiver is null
                    ? (_core is null ? RuntimeGate.AfmCore : RuntimeGate.Receiver)
                    : RuntimeGate.PacketCapture;
                _diagnostics.MarkGateFailure(gate, exception);
            }
            _diagnostics.MarkError(exception);
        }
    }

    private void OnSettingsChanged()
    {
        var token = _lifetimeCancellation?.Token ?? CancellationToken.None;
        _ = Task.Run(async () =>
        {
            try { await ApplyCaptureSettingAsync(token); }
            catch (OperationCanceledException) { }
            catch (Exception exception) { _diagnostics.MarkError(exception); }
        }, token);
    }

    /// <summary>Opens or closes the capture devices to match the on/off switch.</summary>
    private async Task ApplyCaptureSettingAsync(CancellationToken cancellationToken)
    {
        await _captureSwitch.WaitAsync(cancellationToken);
        try
        {
            if (_receiver is null)
                return;

            bool open;
            lock (_deviceGate)
                open = _devices.Count > 0;

            if (_settings.Current.CaptureEnabled && !open)
            {
                await StartPacketCaptureAsync(cancellationToken);
            }
            else if (!_settings.Current.CaptureEnabled && open)
            {
                DisposeCaptureDevices();
                Volatile.Write(ref _selectedDevice, null);
                Interlocked.Exchange(ref _captureEventObserved, 0);
            }
        }
        finally
        {
            _captureSwitch.Release();
        }
    }

    private Task StartPacketCaptureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var discovered = CaptureDeviceList.New();
        var opened = 0;
        foreach (var device in discovered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var probe = ReceiverBuilder.Create().Build();
                _probes[device] = probe;
                device.OnPacketArrival += OnPacketArrival;
                device.Open(new DeviceConfiguration
                {
                    Mode = DeviceModes.None,
                    ReadTimeout = 5000
                });
                device.Filter = "udp";
                device.StartCapture();

                lock (_deviceGate)
                    _devices.Add(device);
                opened++;
            }
            catch
            {
                device.OnPacketArrival -= OnPacketArrival;
                _probes.TryRemove(device, out _);
                try { device.StopCapture(); } catch { }
                try { device.Close(); } catch { }
                (device as IDisposable)?.Dispose();
            }
        }

        if (opened == 0)
            throw new InvalidOperationException("No packet-capture device could be opened. Check Npcap and capture permissions.");

        return Task.CompletedTask;
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        if (sender is not ILiveDevice device || _receiver is null || _core is null)
            return;

        if (Interlocked.Exchange(ref _captureEventObserved, 1) == 0)
            _diagnostics.MarkGateSuccess(RuntimeGate.PacketCapture);

        try
        {
            var packet = capture.GetPacket();
            var udp = Packet.ParsePacket(packet.LinkLayerType, packet.Data).Extract<UdpPacket>();
            if (udp is null)
                return;

            var ip = udp.ParentPacket as IPPacket;
            var datagram = new CapturedDatagram(
                udp.PayloadData,
                packet.Timeval.Date.ToUniversalTime(),
                ip is null ? null : new IPEndPoint(ip.SourceAddress, udp.SourcePort),
                ip is null ? null : new IPEndPoint(ip.DestinationAddress, udp.DestinationPort));

            var selected = Volatile.Read(ref _selectedDevice);
            if (selected is null)
            {
                if (!_probes.TryGetValue(device, out var probe))
                    return;

                var probeResult = probe.Receive(datagram);
                if (!probeResult.HasValidPhotonTraffic)
                    return;

                selected = Interlocked.CompareExchange(ref _selectedDevice, device, null);
                if (selected is not null && !ReferenceEquals(selected, device))
                    return;
                selected = device;
            }

            if (!ReferenceEquals(selected, device))
                return;

            if (ip is not null)
            {
                var sourceIp = ip.SourceAddress.ToString();
                var server = AlbionServers.GetAll().FirstOrDefault(candidate =>
                    candidate.HostIps.Any(prefix => sourceIp.StartsWith(prefix, StringComparison.Ordinal)));
                if (server is not null)
                    _core.Session.SetServer(server);
            }

            _receiver.Receive(datagram);
        }
        catch (Exception exception)
        {
            _diagnostics.MarkError(exception);
        }
    }

    private void OnMarketResponseObserved(MarketObservationInput input)
    {
        try
        {
            _processing.Process(input);
        }
        catch (Exception exception)
        {
            _diagnostics.MarkError(exception);
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _lifetimeCancellation?.Cancel();
        if (_runtimeStartupTask is not null)
        {
            try
            {
                await _runtimeStartupTask.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (_lifetimeCancellation?.IsCancellationRequested == true)
            {
                // Expected when the host stops while reference data or capture setup is in progress.
            }
        }

        DisposeCaptureDevices();
    }

    private void DisposeCaptureDevices()
    {
        ILiveDevice[] devices;
        lock (_deviceGate)
        {
            devices = _devices.ToArray();
            _devices.Clear();
        }

        foreach (var device in devices)
        {
            try { device.OnPacketArrival -= OnPacketArrival; } catch { }
            try { device.StopCapture(); } catch { }
            try { device.Close(); } catch { }
            (device as IDisposable)?.Dispose();
        }
        _probes.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _adapter.MarketResponseObserved -= OnMarketResponseObserved;
        _settings.Changed -= OnSettingsChanged;
        _lifetimeCancellation?.Cancel();
        DisposeCaptureDevices();
        _lifetimeCancellation?.Dispose();
        _core?.Dispose();
        _referenceClient?.Dispose();
        _publicClient?.Dispose();
        _afmClient?.Dispose();
        _backendClient?.Dispose();
    }

    private sealed class AnonymousUploadAuthSession : IUploadAuthSession
    {
        public string? AccountId => null;
        public event Action? AccountChanged
        {
            add { }
            remove { }
        }

        public Task<string?> GetTokenAsync(
            string expectedAccountId,
            bool forceRefresh,
            CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
