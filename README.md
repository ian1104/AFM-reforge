# AFM Reforge

AFM Reforge is a separate project from the legacy `ian1104/albion-market-helper`.

## Product Goal

Build a Black Market Arbitrage Scanner using market data that the user loads by visiting Albion Online markets in person.

The target comparison is:

- Royal cities: Bridgewatch, Martlock, Thetford, Fort Sterling, and Lymhurst
- Black Market

The scanner will rank potential Royal City → Black Market opportunities using observed order prices and quantities, verified order semantics, configurable costs, and data freshness. It must not fabricate data for cities the user has not visited.

## Current Runtime Architecture

```text
Albion Online
      ↓
AFMDataClientCore
      ↓
Packet Capture / Receiver
      ↓
AFM Market Response
      ↓
AFM Reforge Adapter
      ↓
MarketObservation
      ↓
SQLite
      ↓
Query / Grouping / ObservedOrderMetrics
      ↓
UI
```

The runtime host initializes AFM Core, registers the AFM handlers and Reforge's typed market-response subscriptions, and starts packet capture through SharpPcap. G4 is marked PASS only after a real packet-capture callback. G5 and later gates require real market-response and persistence events.

The UI now includes a Korean dashboard, collection history, grouping and detail views, raw-record filters, and a cross-location observed-price-difference research list. The location display resolves the common numeric Albion Data Project IDs above to Korean city names; unknown IDs remain visible as raw IDs and are not guessed. The price-difference list compares the latest captured response per location for matching item, quality, enchantment, response kind, and auction type. It is a research queue only: it does not infer buy/sell direction, executable price, profit, or arbitrage.

## Run

Run the App and open:

```text
http://localhost:5180/
```

On Windows, the default database is stored persistently at:

```text
%LOCALAPPDATA%\\AFM Reforge\\afm-reforge.db
```

The database is kept outside the extracted application folder, so downloading and extracting a newer release does not erase collected market data. On first launch, an existing `afm-reforge.db` beside the older executable is copied into the persistent location if no persistent database exists yet.

If a PC cafe resets the Windows user profile at logout, the database may still be removed by that environment. Back up the DB file after closing the app, or set `AFM_REFORGE_DB` to a durable location.

Override it with:

```text
AFM_REFORGE_DB=/path/to/database
```

For development-only synthetic data, use a separate demo database:

```text
AFM_REFORGE_DEMO=1
```

Demo mode does not start the AFM runtime capture host. Synthetic data is not enabled by default.

## UI Areas

- Overview
- Observations
- Observation Detail
- Groups
- Observed Metrics / captured-record visualization
- Data search and raw record inspection
- Runtime Gate

## Current Development Status

**Phase 1 — Runtime Integration: implementation in progress.**

- AFM Core initialization: implemented; CI build verified.
- Typed market subscriptions: implemented against the pinned AFM ReceiverBuilder.
- Packet capture: SharpPcap host implemented; G4 waits for a real packet callback.
- Market Response → Observation → SQLite: wired in code; requires live Albion verification.
- AFM upload authentication and outbound uploads: intentionally disabled in this local collector host until an account-auth integration is provided.
- Actual PC-room capture and market-response validation: pending.

**Not implemented yet:** human-readable item and city catalog resolution, collection-session and city coverage tracking, explicit freshness bands, verified order-side semantics, transaction-cost model, net-profit calculation, and executable arbitrage ranking.

The meanings of Offers / Requests and the AuctionType values must be verified against live packets and the in-game market before trade direction is assigned.

See `README-PC-CAFE.md` for the runtime validation procedure.
