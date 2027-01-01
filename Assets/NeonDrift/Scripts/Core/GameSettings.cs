using UnityEngine;

namespace NeonDrift
{
    /// <summary>玩家设置：存在 PlayerPrefs 里，开游戏时读一次，改了马上生效并保存。</summary>
    public static class GameSettings
    {
        public static string Language = "en";
        public static float Master = 1f, Weapons = 1f, Effects = 1f, Ambience = 1f, MusicVol = 1f;   // 0–1
        public static float Shake = 1f;                                                 // 屏幕震动强度 0–1
        // 与 Menus 的整数百分比一致。仅输出归零，不改滑条和存档里的原始浮点值。
        internal static float ShakeGain => Mathf.RoundToInt(Shake * 100f) <= 0 ? 0f : Mathf.Clamp01(Shake);
        static float appliedGain = 1f;
        public static bool Fullscreen = true, VSync = true;

        public static void Load()
        {
            // 第一次进游戏：系统是中文就默认中文
            string sys = Application.systemLanguage == SystemLanguage.Chinese || Application.systemLanguage == SystemLanguage.ChineseSimplified
                      || Application.systemLanguage == SystemLanguage.ChineseTraditional ? "zh" : "en";
            Language = PlayerPrefs.GetString("nd.lang", sys);
            Master = PlayerPrefs.GetFloat("nd.vol.master", 1f);
            Weapons = PlayerPrefs.GetFloat("nd.vol.weapons", 1f);
            Effects = PlayerPrefs.GetFloat("nd.vol.effects", 1f);
            Ambience = PlayerPrefs.GetFloat("nd.vol.ambience", 1f);
            MusicVol = PlayerPrefs.GetFloat("nd.vol.music", 1f);
            Shake = PlayerPrefs.GetFloat("nd.shake", 1f);
            Fullscreen = PlayerPrefs.GetInt("nd.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt("nd.vsync", 1) == 1;
            Apply(display: !Application.isEditor);
        }

        public static void Save()
        {
            PlayerPrefs.SetString("nd.lang", Language);
            PlayerPrefs.SetFloat("nd.vol.master", Master);
            PlayerPrefs.SetFloat("nd.vol.weapons", Weapons);
            PlayerPrefs.SetFloat("nd.vol.effects", Effects);
            PlayerPrefs.SetFloat("nd.vol.ambience", Ambience);
            PlayerPrefs.SetFloat("nd.vol.music", MusicVol);
            PlayerPrefs.SetFloat("nd.shake", Shake);
            PlayerPrefs.SetInt("nd.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("nd.vsync", VSync ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>把设置用到游戏上。display：要不要动窗口模式（编辑器里不动）。</summary>
        public static void Apply(bool display = true)
        {
            // 滑条可在 OnGUI 里连改，调低时立即丢弃上一档的脉冲，调回也不重放。
            float gain = ShakeGain;
            if (gain < appliedGain)
            {
                CameraRig.ClearImpulse();
                HitFeel.StopRumble();
            }
            appliedGain = gain;
            if (Loc.Lang != Language) Loc.SetLang(Language);
            Sfx.UserMaster = Master; Sfx.UserWeapons = Weapons; Sfx.UserEffects = Effects; Sfx.SetAmbience(Ambience); Music.UserMusic = MusicVol;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (display && Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
        }
    }
}
