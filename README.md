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

The UI remains observation-centric. It does not yet claim unresolved Snapshot, History, Trend, market-price, recommendation, or arbitrage semantics as completed functionality.

## Run

Run the App and open:

```text
http://localhost:5180/
```

The default database is `afm-reforge.db`.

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

**Not implemented yet:** Collection Session, city collection status, freshness classification, arbitrage calculation, transaction-cost model, and scanner ranking.

The meanings of Offers / Requests and the AuctionType values must be verified against live packets and the in-game market before trade direction is assigned.

See `README-PC-CAFE.md` for the runtime validation procedure.
