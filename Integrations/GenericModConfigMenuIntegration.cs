using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace MinecartTravelMenu
{
    public static class GenericModConfigMenuIntegration
    {
        public static void Register(IMod mod, ModConfig config, Action save)
        {
            var api = mod.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>(
                "spacechase0.GenericModConfigMenu");
            if (api == null) return;

            // Unregister first so re-loads (e.g. via SMAPI reload commands) don't error.
            try { api.Unregister(mod.ModManifest); } catch { /* ignore */ }

            api.Register(
                mod: mod.ModManifest,
                reset: () =>
                {
                    // must mirror the property defaults in ModConfig.cs
                    config.Enabled = true;
                    config.ShowCurrentDestination = true;
                    config.RememberLastDestination = false;
                    config.EnableFavorites = true;
                    config.OpenToFavorites = false;
                    config.ShowSearchBox = false;
                    config.IncludeBuiltCarts = true;
                    config.ShowMapPreviews = true;
                    config.LiveMapFallback = true;
                    config.RenderedPreviewsOnly = true;
                    config.RenderedPreviewZoom = 200;
                    config.DetailedRenders = false;
                    config.DetailedRenderCharacters = true;
                    config.TimeOfDayTint = true;
                    config.ShowRegionSubtitles = true;
                    config.PreviewZoom = 1.0f;
                    config.ShowPrices = true;
                    config.DimUnaffordable = true;
                    config.MaxRowsPerPage = 0;
                    config.PreviousPageKeys = KeybindList.Parse("Left, LeftShoulder");
                    config.NextPageKeys = KeybindList.Parse("Right, RightShoulder");
                    config.VerboseLogging = false;
                },
                save: save
            );

            api.AddSectionTitle(mod.ModManifest, () => ModEntry.T("config.section.title.menu"));

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.Enabled,
                setValue: v => config.Enabled = v,
                name: () => ModEntry.T("config.enabled.name"),
                tooltip: () => ModEntry.T("config.enabled.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.ShowCurrentDestination,
                setValue: v => config.ShowCurrentDestination = v,
                name: () => ModEntry.T("config.showCurrentDestination.name"),
                tooltip: () => ModEntry.T("config.showCurrentDestination.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.RememberLastDestination,
                setValue: v => config.RememberLastDestination = v,
                name: () => ModEntry.T("config.rememberLastDestination.name"),
                tooltip: () => ModEntry.T("config.rememberLastDestination.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.EnableFavorites,
                setValue: v => config.EnableFavorites = v,
                name: () => ModEntry.T("config.enableFavorites.name"),
                tooltip: () => ModEntry.T("config.enableFavorites.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.OpenToFavorites,
                setValue: v => config.OpenToFavorites = v,
                name: () => ModEntry.T("config.openToFavorites.name"),
                tooltip: () => ModEntry.T("config.openToFavorites.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.ShowSearchBox,
                setValue: v => config.ShowSearchBox = v,
                name: () => ModEntry.T("config.showSearchBox.name"),
                tooltip: () => ModEntry.T("config.showSearchBox.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.IncludeBuiltCarts,
                setValue: v => config.IncludeBuiltCarts = v,
                name: () => ModEntry.T("config.includeBuiltCarts.name"),
                tooltip: () => ModEntry.T("config.includeBuiltCarts.description")
            );

            api.AddNumberOption(
                mod: mod.ModManifest,
                getValue: () => config.MaxRowsPerPage,
                setValue: v => config.MaxRowsPerPage = v,
                name: () => ModEntry.T("config.maxRowsPerPage.name"),
                tooltip: () => ModEntry.T("config.maxRowsPerPage.description"),
                min: 0,
                max: 5,
                interval: 1,
                formatValue: v => v == 0 ? ModEntry.T("config.maxRowsPerPage.valueAuto") : v.ToString()
            );

            api.AddSectionTitle(mod.ModManifest, () => ModEntry.T("config.section.title.previews"));

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.ShowMapPreviews,
                setValue: v => config.ShowMapPreviews = v,
                name: () => ModEntry.T("config.showMapPreviews.name"),
                tooltip: () => ModEntry.T("config.showMapPreviews.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.LiveMapFallback,
                setValue: v => config.LiveMapFallback = v,
                name: () => ModEntry.T("config.liveMapFallback.name"),
                tooltip: () => ModEntry.T("config.liveMapFallback.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.RenderedPreviewsOnly,
                setValue: v => config.RenderedPreviewsOnly = v,
                name: () => ModEntry.T("config.renderedPreviewsOnly.name"),
                tooltip: () => ModEntry.T("config.renderedPreviewsOnly.description")
            );

            api.AddNumberOption(
                mod: mod.ModManifest,
                getValue: () => config.RenderedPreviewZoom,
                setValue: v => config.RenderedPreviewZoom = v,
                name: () => ModEntry.T("config.renderedPreviewZoom.name"),
                tooltip: () => ModEntry.T("config.renderedPreviewZoom.description"),
                min: 100,
                max: 600,
                interval: 25,
                formatValue: v => v + "%"
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.DetailedRenders,
                setValue: v => config.DetailedRenders = v,
                name: () => ModEntry.T("config.detailedRenders.name"),
                tooltip: () => ModEntry.T("config.detailedRenders.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.DetailedRenderCharacters,
                setValue: v => config.DetailedRenderCharacters = v,
                name: () => ModEntry.T("config.detailedRenderCharacters.name"),
                tooltip: () => ModEntry.T("config.detailedRenderCharacters.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.TimeOfDayTint,
                setValue: v => config.TimeOfDayTint = v,
                name: () => ModEntry.T("config.timeOfDayTint.name"),
                tooltip: () => ModEntry.T("config.timeOfDayTint.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.ShowRegionSubtitles,
                setValue: v => config.ShowRegionSubtitles = v,
                name: () => ModEntry.T("config.showRegionSubtitles.name"),
                tooltip: () => ModEntry.T("config.showRegionSubtitles.description")
            );

            api.AddNumberOption(
                mod: mod.ModManifest,
                getValue: () => config.PreviewZoom,
                setValue: v => config.PreviewZoom = v,
                name: () => ModEntry.T("config.previewZoom.name"),
                tooltip: () => ModEntry.T("config.previewZoom.description"),
                min: 0.5f,
                max: 2.0f,
                interval: 0.25f
            );

            api.AddSectionTitle(mod.ModManifest, () => ModEntry.T("config.section.title.prices"));

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.ShowPrices,
                setValue: v => config.ShowPrices = v,
                name: () => ModEntry.T("config.showPrices.name"),
                tooltip: () => ModEntry.T("config.showPrices.description")
            );

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.DimUnaffordable,
                setValue: v => config.DimUnaffordable = v,
                name: () => ModEntry.T("config.dimUnaffordable.name"),
                tooltip: () => ModEntry.T("config.dimUnaffordable.description")
            );

            api.AddSectionTitle(mod.ModManifest, () => ModEntry.T("config.section.title.paging"));

            api.AddKeybindList(
                mod: mod.ModManifest,
                getValue: () => config.PreviousPageKeys,
                setValue: v => config.PreviousPageKeys = v,
                name: () => ModEntry.T("config.prevPageKeys.name"),
                tooltip: () => ModEntry.T("config.prevPageKeys.description")
            );

            api.AddKeybindList(
                mod: mod.ModManifest,
                getValue: () => config.NextPageKeys,
                setValue: v => config.NextPageKeys = v,
                name: () => ModEntry.T("config.nextPageKeys.name"),
                tooltip: () => ModEntry.T("config.nextPageKeys.description")
            );

            api.AddSectionTitle(mod.ModManifest, () => ModEntry.T("config.section.title.logging"));

            api.AddBoolOption(
                mod: mod.ModManifest,
                getValue: () => config.VerboseLogging,
                setValue: v => config.VerboseLogging = v,
                name: () => ModEntry.T("config.verboseLogging.name"),
                tooltip: () => ModEntry.T("config.verboseLogging.description")
            );
        }
    }
}
