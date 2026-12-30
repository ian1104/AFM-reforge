using System.Globalization;
using AFMReforge.Core;
using AFMReforge.Infrastructure;

namespace AFMReforge.App;

public static class ReforgeUiEndpoints
{
    private const int BasketRows = 100;

    private sealed record CraftBasketRequest(
        IReadOnlyList<CraftBasketEntry>? Entries, bool? Premium, bool? Focus, string? City, string? BuyCity,
        decimal? Fee, decimal? NutritionFee, bool? Shared);

    private sealed record FlipBasketRequest(IReadOnlyList<FlipBasketEntry>? Entries, bool? Premium);

    public static void Map(WebApplication app, SqliteMarketObservationStore store)
    {
        // Analysis views use one row per order with city ids unified. Raw views keep stored rows.
        IReadOnlyList<MarketRecordView> ReadOrders()
            => MarketRecordNormalizer.LiveOrders(store.Query(new MarketRecordQuery(Limit: int.MaxValue)));

        var recipes = new Lazy<IReadOnlyDictionary<string, CraftRecipe>>(() =>
        {
            using var stream = typeof(ReforgeUiEndpoints).Assembly.GetManifestResourceStream("weapon-recipes.json")
                ?? throw new InvalidOperationException("Recipe resource is missing.");
            return CraftRecipe.Load(stream);
        });

        // Shared material prices are used only when the screen asks for them.
        static SharedMarket? Shared(bool? wanted, SettingsStore settings, AodpStore aodp)
            => wanted == true ? aodp.Read(settings.Current.Aodp.Server) : null;

        app.MapGet("/api/craft/items", () =>
        {
            var wanted = ReadOrders()
                .Where(x => x.LocationId == BlackMarketFlipAnalyzer.BlackMarketLocationId
                    && string.Equals(x.AuctionType, "Request", StringComparison.OrdinalIgnoreCase)
                    && x.ItemTypeId is not null)
                .Select(x => $"{x.ItemTypeId!.Split('@')[0]}@{x.EnchantmentLevel}")
                .Distinct()
                .Where(x => recipes.Value.ContainsKey(x.Split('@')[0]))
                .ToArray();

            return Results.Ok(new { items = recipes.Value.Keys.OrderBy(x => x), wanted });
        });

        app.MapGet("/api/craft/calc", (
            string item, int? enchant, bool? premium, bool? focus, string? city, string? buyCity, decimal? fee, decimal? nutritionFee,
            bool? shared, SettingsStore settings, AodpStore aodp) =>
        {
            if (!recipes.Value.TryGetValue(item, out var recipe))
                return Results.NotFound("제작법이 없는 아이템입니다.");

            var level = enchant ?? 0;
            if (!recipe.Levels.ContainsKey(level))
                return Results.BadRequest("해당 인챈트의 제작법이 없습니다.");

            var options = new CraftOptions(level, premium ?? true, focus ?? false, city, buyCity, fee ?? 0, nutritionFee ?? 0);
            return Results.Ok(new CraftCostCalculator().Calculate(recipe, options, ReadOrders(), DateTimeOffset.UtcNow, Shared(shared, settings, aodp)));
        });

        app.MapGet("/api/craft/candidates", (
            bool? premium, bool? focus, string? city, string? buyCity, decimal? fee, decimal? nutritionFee,
            bool? shared, SettingsStore settings, AodpStore aodp) =>
        {
            var now = DateTimeOffset.UtcNow;
            var options = new CraftOptions(0, premium ?? true, focus ?? false, city, buyCity, fee ?? 0, nutritionFee ?? 0);
            var result = new CraftCandidateScanner().Scan(recipes.Value.Values, options, ReadOrders(), now, Shared(shared, settings, aodp));

            return Results.Ok(new
            {
                result.Demanded,
                result.Computable,
                candidates = result.Candidates.Select(x => new
                {
                    x.ItemTypeId,
                    x.EnchantmentLevel,
                    x.PathKind,
                    x.CraftLocationId,
                    x.CostSilver,
                    x.SaleSilver,
                    x.ProfitSilver,
                    x.ProfitPercent,
                    x.SaleAmount,
                    saleAgeMinutes = Math.Max(0, (now - x.SaleCapturedAt).TotalMinutes),
                    materialAgeMinutes = x.OldestMaterialCapturedAt is { } at
                        ? Math.Max(0, (now - at).TotalMinutes)
                        : (double?)null,
                    x.Stale,
                    x.SellCount,
                    x.TotalProfitSilver,
                    x.LimitedByMaterials,
                    x.UsesShared
                }),
                result.Tasks
            });
        });

        // Baskets live in the browser; these only price them and change nothing.
        static object View(BasketPlan plan, DateTimeOffset now)
        {
            double? Age(DateTimeOffset? at) => at is { } value ? Math.Max(0, (now - value).TotalMinutes) : null;
            return new
            {
                items = plan.Items.Select(x => new
                {
                    x.ItemTypeId, x.EnchantmentLevel, x.Quality, x.Wanted, x.Planned, x.Sellable,
                    x.CostSilver, x.RevenueSilver, x.ProfitSilver, x.MinSalePriceSilver,
                    saleAgeMinutes = Age(x.OldestSaleCapturedAt), x.PathKind, x.CraftLocationId
                }),
                plan.Materials,
                purchases = plan.Purchases.Select(x => new
                {
                    x.ItemTypeId, x.LocationId, x.Quality, x.Amount, x.CostSilver, x.HighestPriceSilver,
                    ageMinutes = Age(x.OldestCapturedAt), x.UsesShared
                }),
                plan.CostSilver, plan.RevenueSilver, plan.ProfitSilver, plan.IncompleteItems
            };
        }

        app.MapPost("/api/basket/craft", (CraftBasketRequest body, SettingsStore settings, AodpStore aodp) =>
        {
            var entries = body.Entries?.Where(x => x?.ItemTypeId is not null).Take(BasketRows).ToArray() ?? [];
            var now = DateTimeOffset.UtcNow;
            var options = new CraftOptions(0, body.Premium ?? true, body.Focus ?? false,
                body.City, body.BuyCity, body.Fee ?? 0, body.NutritionFee ?? 0);
            var plan = new BasketPlanner().PlanCraft(
                recipes.Value, entries, options, ReadOrders(), now, Shared(body.Shared, settings, aodp));
            return Results.Ok(View(plan, now));
        });

        app.MapPost("/api/basket/flip", (FlipBasketRequest body) =>
        {
            var entries = body.Entries?.Where(x => x?.ItemTypeId is not null).Take(BasketRows).ToArray() ?? [];
            var now = DateTimeOffset.UtcNow;
            var plan = new BasketPlanner().PlanFlips(entries, body.Premium ?? true, ReadOrders(), now);
            return Results.Ok(View(plan, now));
        });

        // The screen polls this; nothing is calculated until new data has been stored.
        app.MapGet("/api/alerts", (
            string? stamp, bool? premium, bool? focus, decimal? fee, decimal? nutritionFee,
            bool? flips, bool? crafts, decimal? minProfit, decimal? minPercent, int? maxAge, AlertWatch watch) =>
        {
            watch.Seen();
            var current = store.ReadStamp();
            if (current == stamp)
                return Results.Ok(new { stamp = current, changed = false, alerts = Array.Empty<ProfitAlert>() });

            var options = new AlertOptions(
                flips ?? true, crafts ?? true, minProfit ?? 0, minPercent ?? 0,
                TimeSpan.FromMinutes(Math.Clamp(maxAge ?? 60, 1, 1440)),
                new CraftOptions(0, premium ?? true, focus ?? false, null, null, fee ?? 0, nutritionFee ?? 0));
            var alerts = new AlertFinder()
                .Find(recipes.Value.Values, options, ReadOrders(), DateTimeOffset.UtcNow);
            return Results.Ok(new { stamp = current, changed = true, alerts });
        });

        app.MapGet("/api/item-categories", () =>
        {
            var stream = typeof(ReforgeUiEndpoints).Assembly.GetManifestResourceStream("item-categories.json");
            return stream is null ? Results.NotFound() : Results.Stream(stream, "application/json; charset=utf-8");
        });

        app.MapGet("/api/item-names", () =>
        {
            var stream = typeof(ReforgeUiEndpoints).Assembly.GetManifestResourceStream("item-names-ko.json");
            return stream is null ? Results.NotFound() : Results.Stream(stream, "application/json; charset=utf-8");
        });

        app.MapGet("/api/diagnostics", (RuntimeDiagnosticsState diagnostics) => Results.Ok(diagnostics.Snapshot()));

        app.MapPost("/api/diagnostics/ui-reflection", (Guid? observationId, RuntimeDiagnosticsState diagnostics) =>
        {
            if (!observationId.HasValue)
                return Results.BadRequest(new { error = "ObservationId is required." });

            var observation = store.ReadObservations().FirstOrDefault(x => x.ObservationId == observationId.Value);
            if (observation is null)
                return Results.NotFound(new { error = "Persisted observation was not found." });

            var records = store.Query(new MarketRecordQuery(ObservationId: observationId.Value, Limit: 5000));
            diagnostics.MarkUiReflection();

            return Results.Ok(new
            {
                observationId = observation.ObservationId,
                capturedAt = observation.CapturedAt,
                responseKind = observation.ResponseKind.ToString(),
                recordCount = records.Count,
                diagnostics = diagnostics.Snapshot()
            });
        });

        app.MapGet("/api/overview", () =>
        {
            var observations = store.ReadObservations();
            var records = store.Query(new MarketRecordQuery(Limit: int.MaxValue));

            return Results.Ok(new
            {
                observations = observations.Count,
                records = records.Count,
                itemTypes = records.Where(x => x.ItemTypeId is not null).Select(x => x.ItemTypeId!).Distinct(StringComparer.Ordinal).Count(),
                locations = records.Where(x => !string.IsNullOrWhiteSpace(x.LocationId)).Select(x => MarketRecordNormalizer.NormalizeLocationId(x.LocationId)!).Distinct(StringComparer.Ordinal).Count(),
                latestCapturedAt = records
                    .Select(x => x.CapturedAt)
                    .Where(x => x.HasValue)
                    .OrderByDescending(x => x)
                    .FirstOrDefault(),
                responseKinds = observations
                    .GroupBy(x => x.ResponseKind)
                    .ToDictionary(x => x.Key.ToString(), x => x.Count()),
                environment = string.Equals(Environment.GetEnvironmentVariable("AFM_REFORGE_DEMO"), "1", StringComparison.OrdinalIgnoreCase) ? "DEMO" : "STORED DATA"
            });
        });

        app.MapGet("/api/data-quality", () =>
        {
            var records = store.Query(new MarketRecordQuery(Limit: 100000));
            var observations = store.ReadObservations();
            return Results.Ok(new MarketDataQualityAnalyzer().Analyze(
                records,
                observations.Count,
                DateTimeOffset.UtcNow));
        });

        app.MapGet("/api/observations", (int? limit, int? offset) =>
        {
            var take = Math.Clamp(limit ?? 100, 1, 100_000);
            var skip = Math.Max(offset ?? 0, 0);
            // One query for all records, grouped, instead of one query per observation.
            var byObservation = store.Query(new MarketRecordQuery(Limit: int.MaxValue))
                .ToLookup(x => x.ObservationId);
            var observations = store.ReadObservations()
                .Skip(skip)
                .Take(take)
                .Select(o =>
                {
                    var records = byObservation[o.ObservationId].ToArray();
                    var scope = TryCalculateScope(records);
                    return new
                    {
                        observationId = o.ObservationId,
                        capturedAt = o.CapturedAt,
                        responseKind = o.ResponseKind.ToString(),
                        recordCount = records.Length,
                        scope = scope
                    };
                });

            return Results.Ok(observations);
        });

        app.MapGet("/api/observations/{id:guid}", (Guid id) =>
        {
            var observation = store.ReadObservations().FirstOrDefault(x => x.ObservationId == id);
            if (observation is null)
                return Results.NotFound();

            var records = store.Query(new MarketRecordQuery(ObservationId: id, Limit: 5000));
            return Results.Ok(new
            {
                observationId = observation.ObservationId,
                capturedAt = observation.CapturedAt,
                responseKind = observation.ResponseKind.ToString(),
                recordCount = records.Count,
                scope = TryCalculateScope(records),
                records
            });
        });

        app.MapGet("/api/records", (
            string? itemTypeId,
            string? locationId,
            byte? qualityLevel,
            byte? enchantmentLevel,
            MarketResponseKind? responseKind,
            Guid? observationId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int? limit,
            int? offset,
            string? sort,
            bool? descending,
            HttpContext http) =>
        {
            var query = new MarketRecordQuery(
                ItemTypeId: itemTypeId,
                LocationId: locationId,
                QualityLevel: qualityLevel,
                EnchantmentLevel: enchantmentLevel,
                ResponseKind: responseKind,
                From: from,
                To: to,
                Limit: int.MaxValue,
                ObservationId: observationId);

            // Sort and count the whole filtered set, then return one page of it.
            var rows = MarketRecordSorter.Sort(store.Query(query), sort, descending ?? false);
            http.Response.Headers["X-Total-Count"] = rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

            return Results.Ok(rows
                .Skip(Math.Max(offset ?? 0, 0))
                .Take(Math.Clamp(limit ?? 100, 1, 1000)));
        });

        app.MapGet("/api/groups", (int? limit, int? offset) =>
        {
            var records = ReadOrders().Select(ToDomainRecord).ToArray();
            var grouped = MarketRecordGrouping.GroupByKey(records)
                .OrderByDescending(x => x.Value.Count)
                .Skip(Math.Max(offset ?? 0, 0))
                .Take(Math.Clamp(limit ?? 100, 1, 100_000))
                .ToArray();
            var groups = new List<object>(grouped.Length);
            foreach (var group in grouped)
            {
                groups.Add(new
                {
                    key = group.Key,
                    recordCount = group.Value.Count,
                    metrics = new ObservedOrderMetricsCalculator().Calculate(group.Value)
                });
            }

            return Results.Ok(groups);
        });

        app.MapGet("/api/location-summary", () =>
        {
            var summary = store.Query(new MarketRecordQuery(Limit: int.MaxValue))
                .GroupBy(x => string.IsNullOrWhiteSpace(x.LocationId) ? string.Empty : MarketRecordNormalizer.NormalizeLocationId(x.LocationId)!, StringComparer.Ordinal)
                .Select(group => new
                {
                    locationId = group.Key,
                    recordCount = group.Count(),
                    latestCapturedAt = group
                        .Select(x => x.CapturedAt)
                        .Where(x => x.HasValue)
                        .OrderByDescending(x => x)
                        .FirstOrDefault()
                })
                .OrderByDescending(x => x.recordCount)
                .ToArray();

            return Results.Ok(summary);
        });

        app.MapGet("/api/black-market-flips", (bool? premium, int? limit) =>
        {
            var now = DateTimeOffset.UtcNow;
            var flips = new BlackMarketFlipAnalyzer()
                .Analyze(ReadOrders(), premium ?? true, now)
                .Take(Math.Clamp(limit ?? 1000, 1, 5000))
                .Select(x => new
                {
                    x.ItemTypeId,
                    x.EnchantmentLevel,
                    x.BuyLocationId,
                    x.BuyQualityLevel,
                    x.BuyPriceSilver,
                    x.SellQualityLevel,
                    x.SellPriceSilver,
                    x.TaxSilver,
                    x.ProfitSilver,
                    x.ProfitPercent,
                    x.Amount,
                    buyAgeMinutes = Math.Max(0, (now - x.BuyCapturedAt).TotalMinutes),
                    sellAgeMinutes = Math.Max(0, (now - x.SellCapturedAt).TotalMinutes)
                });

            return Results.Ok(flips);
        });

        app.MapGet("/api/price-checks", (bool? premium, int? fresh, int? sharedHours, bool? shared,
            SettingsStore settings, AodpStore aodp) =>
        {
            var now = DateTimeOffset.UtcNow;
            var history = store.Query(new MarketRecordQuery(Limit: int.MaxValue));
            var checks = new OneSidedPriceFinder().Find(
                MarketRecordNormalizer.LiveOrders(history), history, premium ?? true,
                TimeSpan.FromMinutes(Math.Clamp(fresh ?? 60, 10, 1440)), now,
                (shared ?? true) ? aodp.Read(settings.Current.Aodp.Server) : null,
                TimeSpan.FromHours(Math.Clamp(sharedHours ?? 6, 1, 72)));

            object Side(PriceEstimate x) => new
            {
                x.LocationId,
                x.Quality,
                x.PriceSilver,
                source = x.Source.ToString(),
                x.Samples,
                ageMinutes = Math.Max(0, (now - x.SeenAt).TotalMinutes)
            };

            return Results.Ok(checks.Take(3000).Select(x => new
            {
                x.ItemTypeId,
                x.EnchantmentLevel,
                buy = Side(x.Buy),
                sell = Side(x.Sell),
                x.EstimatedProfitSilver,
                x.EstimatedProfitPercent,
                x.BlackMarketWeeklyCount,
                x.Suspicious
            }));
        });

        app.MapGet("/api/city-trades", (string? from, string? to, string? buy, string? sell, bool? premium, bool? losses) =>
        {
            static TradeMethod Method(string? value)
                => string.Equals(value, "order", StringComparison.OrdinalIgnoreCase) ? TradeMethod.PlaceOrder : TradeMethod.Instant;

            var now = DateTimeOffset.UtcNow;
            var options = new CityTradeOptions(Method(buy), Method(sell), premium ?? true, from, to);
            var trades = new CityTradeAnalyzer().Analyze(ReadOrders(), options, now);

            return Results.Ok(new
            {
                compared = trades.Count,
                trades = trades
                    .Where(x => losses == true || x.ProfitSilver > 0)
                    .Take(20_000)
                    .Select(x => new
                    {
                        x.ItemTypeId,
                        x.EnchantmentLevel,
                        x.QualityLevel,
                        x.BuyLocationId,
                        x.BuyPriceSilver,
                        x.SellLocationId,
                        x.SellPriceSilver,
                        x.FeeSilver,
                        x.ProfitSilver,
                        x.ProfitPercent,
                        x.Amount,
                        buyAgeMinutes = Math.Max(0, (now - x.BuyCapturedAt).TotalMinutes),
                        sellAgeMinutes = Math.Max(0, (now - x.SellCapturedAt).TotalMinutes)
                    })
            });
        });

        app.MapGet("/api/price-spreads", (int? limit, string? type) =>
        {
            var rows = ReadOrders();
            var candidates = new ObservedPriceSpreadAnalyzer()
                .Analyze(rows)
                .Where(x => string.IsNullOrWhiteSpace(type)
                    || x.AuctionType.Equals(type, StringComparison.OrdinalIgnoreCase))
                .Take(Math.Clamp(limit ?? 100, 1, 100_000))
                .Select(x => new
                {
                    x.ItemTypeId,
                    x.QualityLevel,
                    x.EnchantmentLevel,
                    responseKind = x.ResponseKind.ToString(),
                    x.AuctionType,
                    x.LocationCount,
                    x.LowestPriceLocationId,
                    x.LowestObservedUnitPriceSilver,
                    x.HighestPriceLocationId,
                    x.HighestObservedUnitPriceSilver,
                    x.ObservedSpreadSilver,
                    x.ObservedSpreadPercent,
                    x.LatestCapturedAt,
                    ageMinutes = Math.Max(0, (DateTimeOffset.UtcNow - x.LatestCapturedAt).TotalMinutes),
                    x.RecordCount,
                    classification = "OBSERVED_PRICE_DIFFERENCE",
                    recommendationStatus = "RESEARCH_ONLY"
                });

            return Results.Ok(candidates);
        });

        app.MapGet("/api/groups/records", (
            string itemTypeId,
            string locationId,
            byte qualityLevel,
            byte enchantmentLevel,
            MarketOrderType auctionType) =>
        {
            var filtered = OrdersOfGroup(ReadOrders(), itemTypeId, locationId, qualityLevel, enchantmentLevel, auctionType);

            return Results.Ok(filtered);
        });

        app.MapGet("/api/analysis", (
            string itemTypeId,
            string locationId,
            byte qualityLevel,
            byte enchantmentLevel,
            MarketOrderType auctionType) =>
        {
            var rows = OrdersOfGroup(ReadOrders(), itemTypeId, locationId, qualityLevel, enchantmentLevel, auctionType);
            var records = rows.Select(ToDomainRecord).ToArray();

            var metrics = new ObservedOrderMetricsCalculator().Calculate(records);
            return Results.Ok(new
            {
                key = new MarketGroupingKey(itemTypeId, locationId, qualityLevel, enchantmentLevel, auctionType),
                metrics,
                points = rows
                    .OrderBy(x => x.CapturedAt)
                    .Select(x => new
                    {
                        x.StorageRecordId,
                        x.CapturedAt,
                        x.UnitPriceSilver,
                        x.Amount
                    })
            });
        });
    }

    private static MarketRecordView[] OrdersOfGroup(
        IReadOnlyList<MarketRecordView> orders,
        string itemTypeId,
        string locationId,
        byte qualityLevel,
        byte enchantmentLevel,
        MarketOrderType auctionType)
    {
        var location = MarketRecordNormalizer.NormalizeLocationId(locationId);
        return orders
            .Where(x => x.ItemTypeId == itemTypeId
                && x.LocationId == location
                && x.QualityLevel == qualityLevel.ToString(CultureInfo.InvariantCulture)
                && x.EnchantmentLevel == enchantmentLevel.ToString(CultureInfo.InvariantCulture)
                && x.AuctionType == auctionType.ToString())
            .ToArray();
    }

    private static object TryCalculateScope(IReadOnlyList<MarketRecordView> rows)
    {
        var records = rows.Select(ToDomainRecord).ToArray();
        var scope = new MarketObservationScopeCalculator().Calculate(records);

        return new
        {
            itemTypes = scope.ItemTypeIds,
            locations = scope.LocationIds,
            qualities = scope.QualityLevels,
            enchantments = scope.EnchantmentLevels,
            auctionTypes = scope.AuctionTypes.Select(x => x.ToString()).ToArray()
        };
    }

    private static MarketRecord ToDomainRecord(MarketRecordView row)
        => new(
            ParseUlong(row.OrderId, nameof(row.OrderId)),
            row.ItemTypeId ?? string.Empty,
            row.ItemGroupTypeId ?? string.Empty,
            row.LocationId ?? string.Empty,
            ParseByte(row.QualityLevel, nameof(row.QualityLevel)),
            ParseByte(row.EnchantmentLevel, nameof(row.EnchantmentLevel)),
            ParseUlong(row.UnitPriceSilver, nameof(row.UnitPriceSilver)),
            checked((uint)ParseUlong(row.Amount, nameof(row.Amount))),
            Enum.TryParse<MarketOrderType>(row.AuctionType, out var auctionType) ? auctionType : MarketOrderType.Unknown,
            row.Expires ?? string.Empty,
            ParseUlong(row.DistanceFee, nameof(row.DistanceFee)));

    private static ulong ParseUlong(string? value, string name)
        => ulong.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Stored {name} value is not a valid unsigned integer.");

    private static byte ParseByte(string? value, string name)
        => byte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Stored {name} value is not a valid byte.");
}