# .NET 10 → .NET 11 migration plan

Integration branch: `demo/migration`. Each slice lands as its own PR into it, is built with `dotnet build src/NopCommerce.sln -c Release`, tested with `dotnet test src/Tests/Nop.Tests/Nop.Tests.csproj -c Release`, and verified live with the `verify-nopcommerce` skill (search and cart journeys at minimum) before the next slice starts.

Target: SDK `11.0.100` (GA), TFM `net11.0`. Starting point: every project is on `net10.0` with SDK `10.0.100` pinned in `global.json`.

## Why the slices go bottom-up with multi-targeting

A `net10.0` project cannot reference a `net11.0` project (NU1201). The reference graph below means a plain single-TFM retarget can't move one layer at a time:

```
Nop.Core ← Nop.Data ← Nop.Services ← Nop.Web.Framework ← Nop.Web ← Nop.Tests
                                      ↑                    ↑
                     14 plugins (Framework only)      16 plugins (incl. all 3 Payments)
```

So the libraries move by **multi-targeting** (`<TargetFrameworks>net10.0;net11.0</TargetFrameworks>`): each slice adds a `net11.0` build of its projects while net10 consumers keep resolving the `net10.0` asset. The host (`Nop.Web`) switches the running app to net11 in slice 3. Plugins can't multi-target, because each writes to a fixed `OutDir` (`Presentation/Nop.Web/Plugins/<Name>`) with no TFM segment, so they flip straight to `net11.0` once the host runs on net11 (slices 4 and 5). Slice 6 drops `net10.0` everywhere.

Prior work reused: the all-at-once stack [#38](https://github.com/ian-cursor-demo/nopCommerce/pull/38) → [#39](https://github.com/ian-cursor-demo/nopCommerce/pull/39) → [#41](https://github.com/ian-cursor-demo/nopCommerce/pull/41) → [#42](https://github.com/ian-cursor-demo/nopCommerce/pull/42) → [#43](https://github.com/ian-cursor-demo/nopCommerce/pull/43). Its centralized TFM, package alignment and test fallout are assigned to the slices below instead of being redone.

## Sensitive paths

Confirmed in this fork:

- `src/Plugins/Nop.Plugin.Payments.CheckMoneyOrder/`
- `src/Plugins/Nop.Plugin.Payments.Manual/`
- `src/Plugins/Nop.Plugin.Payments.PayPalCommerce/`
- `src/Libraries/Nop.Services/Customers/` (`CustomerService.cs`, `CustomerRegistrationService.cs`, `CustomerReportService.cs`, `DeleteGuestsTask.cs`, `Caching/`, …)

## Slices

| # | Slice | Projects | Change | Sensitive |
| --- | --- | --- | --- | --- |
| 1 | Core libraries | `Nop.Core`, `Nop.Data` | Multi-target `net10.0;net11.0`; `global.json` → SDK `11.0.100` | No |
| 2 | Services | `Nop.Services` | Multi-target `net10.0;net11.0` | **Yes**: recompiles `Nop.Services/Customers/` for net11 (no file edits there expected) |
| 3 | Web framework + host | `Nop.Web.Framework`, `Nop.Web`, `Nop.Tests` | Multi-target; the app runs from `bin/Release/net11.0`; `nopverify.sh` learns the TFM path; tests run on both runtimes | No |
| 4 | Plugins batch A (Framework-only refs) | 14 plugins below | Single-target `net11.0` | No |
| 5 | Plugins batch B (Nop.Web refs) | 16 plugins below | Single-target `net11.0` | **Yes**: edits all three `Payments.*` project files |
| 6 | Finalize | `src/Directory.Build.props`, all multi-targeted projects, `Nop.Tests`, `ClearPluginAssemblies`, `Dockerfile`, CI | `net11.0` only; drop `net10.0`; images `sdk/aspnet:11.0-alpine`; CI `11.0.x` | Touches no files under sensitive paths if slice 5 already removed their explicit TFMs |

### Slice 1: core libraries

- `src/Libraries/Nop.Core/Nop.Core.csproj`, `src/Libraries/Nop.Data/Nop.Data.csproj`: clear the inherited `TargetFramework` and set `TargetFrameworks` to `net10.0;net11.0`.
- `global.json`: `11.0.100`, `rollForward: latestFeature`. The 11 SDK still builds the `net10.0` projects.
- Package versions unchanged; the 9.0.x ASP.NET packages in `Nop.Core` resolve for `net11.0`. Alignment to 11.0.0 is slice 3 (from #41).

### Slice 2: services

- `src/Libraries/Nop.Services/Nop.Services.csproj` multi-targets.
- `ShippingService.GetDimensionsAsync` cube root: `Math.Pow(v, 1.0/3.0)` → `Math.Cbrt(v)` (from #39). It only bites when tests or the app run on the net11 runtime, so it can also land in slice 3.
- Review: `Nop.Services/Customers/` is recompiled for net11; review any warning raised there as a sensitive change.

### Slice 3: web framework, host and test runtime

- `Nop.Web.Framework`, `Nop.Web`, `Nop.Tests` multi-target. The app is launched from `bin/Release/net11.0`, so `.cursor/skills/verify-nopcommerce/scripts/nopverify.sh` must stop hard-coding `net10.0`.
- Package alignment from #41: `Microsoft.AspNetCore.Mvc.NewtonsoftJson`, `Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation`, `Microsoft.Extensions.Caching.StackExchangeRedis` 9.0.9 → 11.0.0; `System.Configuration.ConfigurationManager` → 11.0.0; remove `System.IO.FileSystem.AccessControl` (inbox, NU1510). Keep `AddRazorRuntimeCompilation()` (plugin views are loose `.cshtml`) and suppress ASPDEPR003 at the call site.
- Test fallout from #39/#41 on the net11 runtime: NUnit `[TestCase]` doubles no longer convert to exact decimals (use string literals); Sqlite 11 treats double-quoted strings as identifiers (`SqLiteNopDataProvider` must single-quote); ignore `TestGetNopLatestVersion` when GitHub rate-limits.

### Slice 4: plugins batch A (reference `Nop.Web.Framework` only)

`DiscountRules.CustomerRoles`, `ExchangeRate.EcbExchange`, `ExternalAuth.Facebook`, `Misc.AzureBlob`, `Misc.CloudflareImages`, `Misc.Dynamics365`, `Misc.NopMobileApp`, `Misc.OmnibusDirective`, `Misc.PowerBI`, `Misc.WebApi.Frontend`, `MultiFactorAuth.GoogleAuthenticator`, `Pickup.PickupInStore`, `Search.Lucene`, `Shipping.UPS`.

- `Microsoft.AspNetCore.Authentication.Facebook` 10.0.1 → 11.0.0.
- `Azure.Storage.Blobs` 12.26.0 → 12.30.1 needs an explicit `Azure.Core` 1.60.0 pin in both `Nop.Core` and the plugin, and `GetBlobsAsync(..., CancellationToken.None)` in `AzureThumbService` (from #42).

### Slice 5: plugins batch B (reference `Nop.Web`) — sensitive

`Misc.Brevo`, `Misc.Forums`, `Misc.News`, `Misc.Omnisend`, `Misc.Polls`, `Misc.RFQ`, `Misc.Zettle`, **`Payments.CheckMoneyOrder`**, **`Payments.Manual`**, **`Payments.PayPalCommerce`**, `Shipping.FixedByWeightByTotal`, `Tax.Avalara`, `Tax.FixedOrByCountryStateZip`, `Widgets.FacebookPixel`, `Widgets.GoogleAnalytics`, `Widgets.Swiper`.

- Verification must include the checkout journey with Check / Money Order. PayPal Commerce needs live credentials; report it as unproven.

### Slice 6: finalize

- `src/Directory.Build.props` → `net11.0`; remove the per-project `TargetFrameworks` and every explicit plugin `TargetFramework` (centralization from #38).
- `src/Build/src/ClearPluginAssemblies/ClearPluginAssemblies.csproj` and `src/Build/ClearPluginAssemblies.proj` → `net11.0`; rebuild the committed `ClearPluginAssemblies.dll` and `.runtimeconfig.json` so plugin post-build cleanup runs on an 11-only runtime (#39).
- `Dockerfile` `sdk:10.0-alpine` / `aspnet:10.0-alpine` → `11.0-alpine`; `.github/workflows/dotnet.yml` `dotnet-version: 11.0.x`.
- Third-party bumps from #42 (SqlClient 7.1.2 + `Microsoft.Extensions.Caching.SqlServer` 11.0.0 together, FluentMigrator 8, linq2db 6.5, MySqlConnector 3, test stack) as a separate PR on top, with the SQL Server 2016 caveat.

## Inventory

All 37 projects at the start of the migration. "inherited" means the project has no `TargetFramework` of its own and gets `net10.0` from `src/Directory.Build.props`. `src/Build/ClearPluginAssemblies.proj` (not a `.csproj`) also sets `net10.0`.

| Project | TargetFramework | Project references | Package references |
| --- | --- | --- | --- |
| `src/Build/src/ClearPluginAssemblies/ClearPluginAssemblies.csproj` | net10.0 | - | - |
| `src/Libraries/Nop.Core/Nop.Core.csproj` | net10.0 (inherited) | - | Autofac.Extensions.DependencyInjection 10.0.0, AutoMapper 14.0.0, Azure.Identity 1.16.0, Microsoft.AspNetCore.Mvc.NewtonsoftJson 9.0.9, Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation 9.0.9, Microsoft.Extensions.Caching.StackExchangeRedis 9.0.9, Microsoft.Extensions.Caching.SqlServer 9.0.9, Nito.AsyncEx.Coordination 5.1.2, System.IO.FileSystem.AccessControl 5.0.0 |
| `src/Libraries/Nop.Data/Nop.Data.csproj` | net10.0 (inherited) | Nop.Core | FluentMigrator 7.2.0, FluentMigrator.Runner 7.2.0, linq2db 6.2.1, Microsoft.Data.SqlClient 6.1.1, Npgsql 10.0.2, MySqlConnector 2.5.0, System.Configuration.ConfigurationManager 10.0.1 |
| `src/Libraries/Nop.Services/Nop.Services.csproj` | net10.0 (inherited) | Nop.Core, Nop.Data | ClosedXML 0.105.0, elFinder.NetCore 1.6.0, Google.Apis.Auth 1.70.0, HarfBuzzSharp.NativeAssets.Linux 8.3.1.1, MailKit 4.13.0, Markdig 0.42.0, MaxMind.GeoIP2 5.3.0, PdfRpt.Core 1.5.15, System.ServiceModel.Http 8.1.2, SkiaSharp 3.119.1, SkiaSharp.NativeAssets.Linux.NoDependencies 3.119.1, Svg.Skia 3.0.6, System.Linq.Dynamic.Core 1.6.7 |
| `src/Plugins/Nop.Plugin.DiscountRules.CustomerRoles/Nop.Plugin.DiscountRules.CustomerRoles.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.ExchangeRate.EcbExchange/Nop.Plugin.ExchangeRate.EcbExchange.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.ExternalAuth.Facebook/Nop.Plugin.ExternalAuth.Facebook.csproj` | net10.0 | Nop.Web.Framework | Microsoft.AspNetCore.Authentication.Facebook 10.0.1 |
| `src/Plugins/Nop.Plugin.Misc.AzureBlob/Nop.Plugin.Misc.AzureBlob.csproj` | net10.0 | Nop.Web.Framework | Azure.Storage.Blobs 12.26.0 |
| `src/Plugins/Nop.Plugin.Misc.Brevo/Nop.Plugin.Misc.Brevo.csproj` | net10.0 | Nop.Web | brevo_csharp 1.0.0 |
| `src/Plugins/Nop.Plugin.Misc.CloudflareImages/Nop.Plugin.Misc.CloudflareImages.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.Dynamics365/Nop.Plugin.Misc.Dynamics365.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.Forums/Nop.Plugin.Misc.Forums.csproj` | net10.0 | Nop.Web | Humanizer 3.0.1 |
| `src/Plugins/Nop.Plugin.Misc.News/Nop.Plugin.Misc.News.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Misc.NopMobileApp/Nop.Plugin.Misc.NopMobileApp.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.OmnibusDirective/Nop.Plugin.Misc.OmnibusDirective.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.Omnisend/Nop.Plugin.Misc.Omnisend.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Misc.Polls/Nop.Plugin.Misc.Polls.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Misc.PowerBI/Nop.Plugin.Misc.PowerBI.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.RFQ/Nop.Plugin.Misc.RFQ.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Misc.WebApi.Frontend/Nop.Plugin.Misc.WebApi.Frontend.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Misc.Zettle/Nop.Plugin.Misc.Zettle.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.MultiFactorAuth.GoogleAuthenticator/Nop.Plugin.MultiFactorAuth.GoogleAuthenticator.csproj` | net10.0 | Nop.Web.Framework | GoogleAuthenticator 3.2.0 |
| `src/Plugins/Nop.Plugin.Payments.CheckMoneyOrder/Nop.Plugin.Payments.CheckMoneyOrder.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Payments.Manual/Nop.Plugin.Payments.Manual.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Payments.PayPalCommerce/Nop.Plugin.Payments.PayPalCommerce.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Pickup.PickupInStore/Nop.Plugin.Pickup.PickupInStore.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Search.Lucene/Nop.Plugin.Search.Lucene.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Shipping.FixedByWeightByTotal/Nop.Plugin.Shipping.FixedByWeightByTotal.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Shipping.UPS/Nop.Plugin.Shipping.UPS.csproj` | net10.0 | Nop.Web.Framework | - |
| `src/Plugins/Nop.Plugin.Tax.Avalara/Nop.Plugin.Tax.Avalara.csproj` | net10.0 | Nop.Web | Avalara.AvaTax 23.5.0 |
| `src/Plugins/Nop.Plugin.Tax.FixedOrByCountryStateZip/Nop.Plugin.Tax.FixedOrByCountryStateZip.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Widgets.FacebookPixel/Nop.Plugin.Widgets.FacebookPixel.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Widgets.GoogleAnalytics/Nop.Plugin.Widgets.GoogleAnalytics.csproj` | net10.0 | Nop.Web | - |
| `src/Plugins/Nop.Plugin.Widgets.Swiper/Nop.Plugin.Widgets.Swiper.csproj` | net10.0 | Nop.Web | - |
| `src/Presentation/Nop.Web.Framework/Nop.Web.Framework.csproj` | net10.0 (inherited) | Nop.Core, Nop.Data, Nop.Services | DeepL.net 1.15.0, FluentValidation 12.1.1, FluentValidation.DependencyInjectionExtensions 12.1.1, Google.Cloud.Translation.V2 3.4.0, LigerShark.WebOptimizer.Core 3.0.477, WebMarkupMin.AspNetCoreLatest 2.20.0, WebMarkupMin.NUglify 2.20.0 |
| `src/Presentation/Nop.Web/Nop.Web.csproj` | net10.0 (inherited) | Nop.Core, Nop.Data, Nop.Services, Nop.Web.Framework | - |
| `src/Tests/Nop.Tests/Nop.Tests.csproj` | net10.0 (inherited) | Nop.Web | AwesomeAssertions 9.4.0, Microsoft.Data.Sqlite 10.0.5, Microsoft.NET.Test.Sdk 18.3.0, Moq 4.20.72, NUnit 4.5.1, NUnit3TestAdapter 6.2.0 |
