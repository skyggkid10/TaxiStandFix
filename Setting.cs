using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;

namespace TaxiStandFix
{
    [FileLocation("TaxiStandFix")]
    public class Setting : ModSetting
    {
        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        public bool EnableMod { get; set; }

        public override void SetDefaults()
        {
            EnableMod = true;
        }
    }

    public class SettingLocale : IDictionarySource
    {
        private readonly Setting m_Setting;
        private readonly string m_Language;

        public SettingLocale(Setting setting, string language)
        {
            m_Setting = setting;
            m_Language = language;
        }

        // Traditional Chinese, Simplified Chinese, and English for every other language.
        private string Pick(string english, string traditional, string simplified)
        {
            return m_Language == "zh-HANT" ? traditional : m_Language == "zh-HANS" ? simplified : english;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), Pick("Taxi Stand Crowd Fix", "招呼站人群修正", "招呼站人群修复") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.EnableMod)), Pick("Enable mod", "啟用模組", "启用模组") },
                {
                    m_Setting.GetOptionDescLocaleID(nameof(Setting.EnableMod)),
                    Pick("Passers-by no longer treat taxi stands as leisure spots, so they do not circle there. People who want a taxi are not affected. Can be switched at any time.",
                        "不讓路過的行人把計程車招呼站當休閒地點，避免他們在原地打轉。真的要搭計程車的人不受影響。可以在遊戲中隨時切換。",
                        "不让路过的行人把出租车招呼站当作休闲地点，避免他们在原地打转。真正要打车的人不受影响。可以在游戏中随时切换。")
                },
            };
        }

        public void Unload()
        {
        }
    }
}
