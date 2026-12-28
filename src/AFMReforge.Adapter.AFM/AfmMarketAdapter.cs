using AFMDataClient.Core;
using AFMReforge.Core;
using Albion.Network;
using AlbionDataAvalonia.Shared;
using AlbionDataAvalonia.Network.Responses;

namespace AFMReforge.Adapter.AFM;

public sealed class AfmMarketAdapter
{
    private readonly MarketOrderMapper _marketOrderMapper;
    private readonly RuntimeDiagnosticsState? _diagnostics;

    public AfmMarketAdapter(MarketOrderMapper? marketOrderMapper = null, RuntimeDiagnosticsState? diagnostics = null)
    {
        _marketOrderMapper = marketOrderMapper ?? new MarketOrderMapper();
        _diagnostics = diagnostics;
    }

    public event Action<MarketObservationInput>? MarketResponseObserved;

    public IPhotonReceiver BuildConfiguredReceiver(ClientCore afmCore)
    {
        ArgumentNullException.ThrowIfNull(afmCore);
        try
        {
            var builder = ReceiverBuilder.Create();
            afmCore.RegisterHandlers(builder);
            RegisterTypedMarketSubscriptions(builder);
            var receiver = builder.Build();
            _diagnostics?.MarkReceiverInitialized();
            return receiver;
        }
        catch (Exception exception)
        {
            _diagnostics?.MarkGateFailure(RuntimeGate.Receiver, exception);
            throw;
        }
    }

    public void ProcessMockResponse<TResponse>(TResponse response) where TResponse : class
        => MarketResponseObserved?.Invoke(Map(response));

    public void RegisterTypedMarketSubscriptions(ReceiverBuilder receiverBuilder)
    {
        ArgumentNullException.ThrowIfNull(receiverBuilder);

        // AFM Core handlers run at priority 100. Reforge observes the same
        // decoded response at priority 0, after AFM's own response handling.
        receiverBuilder.SubscribeResponse<AuctionGetOffersResponse>(
            (int)OperationCodes.AuctionGetOffers,
            response => Observe(response));

        receiverBuilder.SubscribeResponse<AuctionGetRequestsResponse>(
            (int)OperationCodes.AuctionGetRequests,
            response => Observe(response));

        receiverBuilder.SubscribeResponse<AuctionGetLoadoutOffersResponse>(
            (int)OperationCodes.AuctionGetLoadoutOffers,
            response => Observe(response));
    }

    private Task Observe<TResponse>(TResponse response) where TResponse : class
    {
        MarketResponseObserved?.Invoke(Map(response));
        return Task.CompletedTask;
    }

    public MarketObservationInput Map<TResponse>(TResponse response) where TResponse : class
    {
        try
        {
            var kind = response switch
            {
                AuctionGetOffersResponse => MarketResponseKind.Offers,
                AuctionGetRequestsResponse => MarketResponseKind.Requests,
                AuctionGetLoadoutOffersResponse => MarketResponseKind.LoadoutOffers,
                _ => throw new ArgumentException($"Unsupported market response type: {response.GetType().FullName}", nameof(response))
            };

            var ordersValue = GetMember(response, "marketOrders");
            var records = ordersValue is System.Collections.IEnumerable enumerable
                ? enumerable.Cast<object>().Select(_marketOrderMapper.Map).ToArray()
                : [];

            var capturedAt = ToDateTimeOffset(GetMember(response, "CapturedAt"));
            _diagnostics?.MarkMarketResponse(kind, records.Length, capturedAt);
            _diagnostics?.MarkAdapterConversion(records.Length);

            return new MarketObservationInput(
                response.GetType().Name,
                kind,
                GetMember(response, "OperationCode"),
                capturedAt,
                records);
        }
        catch (Exception exception)
        {
            _diagnostics?.MarkGateFailure(RuntimeGate.MarketResponse, exception);
            _diagnostics?.MarkGateFailure(RuntimeGate.Adapter, exception);
            throw;
        }
    }

    private static object? GetMember(object value, string name)
    {
        var type = value.GetType();
        var property = type.GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.IgnoreCase);
        if (property is not null) return property.GetValue(value);
        var field = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.IgnoreCase);
        return field?.GetValue(value);
    }

    private static DateTimeOffset? ToDateTimeOffset(object? value)
    {
        if (value is DateTimeOffset dto) return dto;
        if (value is DateTime dt) return new DateTimeOffset(dt);
        return value is null ? null : DateTimeOffset.TryParse(value.ToString(), out var parsed) ? parsed : null;
    }
}
