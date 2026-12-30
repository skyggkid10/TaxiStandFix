using Colossal.IO.AssetDatabase;
#if !QUIET
using Colossal.Logging;
#endif
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Simulation;

namespace TaxiStandFix
{
    public class Mod : IMod
    {
#if !QUIET
        public static ILog log = LogManager.GetLogger("TaxiStandFix.Mod").SetShowsErrorsInUI(false);
#endif

        public static Setting Settings { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
#if !QUIET
            log.Info(nameof(OnLoad));
#endif

            Settings = new Setting(this);
            Settings.RegisterInOptionsUI();
            var localization = GameManager.instance.localizationManager;
            foreach (string language in localization.GetSupportedLocales())
            {
                localization.AddSource(language, new SettingLocale(Settings, language));
            }
            AssetDatabase.global.LoadSettings("TaxiStandFix", Settings, new Setting(this));

            updateSystem.UpdateBefore<TaxiStandFixSystem, ResidentAISystem>(SystemUpdatePhase.GameSimulation);
#if !QUIET
            updateSystem.UpdateAt<FpsSystem>(SystemUpdatePhase.Rendering);
#endif
        }

        public void OnDispose()
        {
            Settings?.UnregisterInOptionsUI();
            Settings = null;
        }
    }
}
