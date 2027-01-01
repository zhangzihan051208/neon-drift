using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 幽灵频道 AI 的出场顺序（设定见《世界观与设定》「出场顺序」）：每个 AI 住在一个区域，零第一次走进那个区域时，
    /// 那一章的入侵换成它的登场剧情（对话页面 DialogueScene，对白在 StreamingAssets/Channel/debuts.json）。登场过的 AI 进入入侵池，以后主动来找零。
    ///   登场记录存在 PlayerPrefs（nd.ai.met.&lt;id&gt;），跨局保留。
    ///   老家区域还没做进游戏的 AI，先当作已经登场（不然现在只有门客会来）；区域做出来后把它加进 BuiltRegions 就会恢复正常登场。
    /// </summary>
    public static class AiDebut
    {
        [Serializable] public class Line { public string who, en, zh; public string Text => Loc.Lang == "en" ? en : zh; }
        [Serializable] public class Debut
        {
            public string id, region, name, nameZh, color; public Line[] lines;
            public string DisplayName => Loc.Lang == "en" ? name : nameZh;
            public Color Col => Sprites.Hex(color);
        }
        [Serializable] class File_ { public Debut[] debuts; }

        /// <summary>已经做进游戏的区域。现在只有积水区。</summary>
        static readonly HashSet<string> BuiltRegions = new HashSet<string> { "flooded" };
        /// <summary>当前所在区域（以后有多个区域时由 WorldBuilder 设置）。</summary>
        public static string CurrentRegion = "flooded";

        static Dictionary<string, Debut> data;
        static int lastAi = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { data = null; lastAi = -1; }

        static void Load()
        {
            if (data != null) return;
            data = new Dictionary<string, Debut>();
            string p = Path.Combine(Application.streamingAssetsPath, "Channel", "debuts.json");
            if (!File.Exists(p)) return;
            var f = JsonUtility.FromJson<File_>(File.ReadAllText(p));
            if (f?.debuts != null) foreach (var d in f.debuts) data[d.id] = d;
        }

        public static Debut Get(string id) { Load(); return data.TryGetValue(id, out var d) ? d : null; }
        public static IEnumerable<string> Ids { get { Load(); return data.Keys; } }

        static string Key(string id) => "nd.ai.met." + id;
        static int Runs => PlayerPrefs.GetInt("nd.runs", 0);

        /// <summary>这个 AI 登场过没有（老家还没做的当作登场过）。</summary>
        public static bool Met(string id)
        {
            var d = Get(id);
            if (d != null && !BuiltRegions.Contains(d.region)) return true;
            return PlayerPrefs.GetInt(Key(id), 0) == 1;
        }

        public static void MarkMet(string id)
        {
            if (PlayerPrefs.GetInt(Key(id), 0) == 1) return;
            PlayerPrefs.SetInt(Key(id), 1); PlayerPrefs.SetInt(Key(id) + ".run", Runs); PlayerPrefs.Save();
        }

        /// <summary>每开一局调一次：记局数，用来给刚登场的 AI 加权。</summary>
        public static void OnRunStart()
        {
            // 离屏回归需读到既有局数，但不能把检查本身算成玩家新开的一局。
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoshot") >= 0)
            {
                Debug.Log($"AutoShot preferences loaded={Runs >= 0}, language={GameSettings.Language}, run counter unchanged");
                return;
            }
            PlayerPrefs.SetInt("nd.runs", Runs + 1);
        }

        /// <summary>调试：清空登场记录。</summary>
        public static void ResetAll() { Load(); foreach (var id in data.Keys) { PlayerPrefs.DeleteKey(Key(id)); PlayerPrefs.DeleteKey(Key(id) + ".run"); } PlayerPrefs.Save(); }

        /// <summary>这一章该登场的 AI（Protocols.AiId 的下标），没有返回 -1。</summary>
        public static int DueHere()
        {
            for (int i = 0; i < Protocols.AiId.Length; i++)
            {
                var d = Get(Protocols.AiId[i]);
                if (d != null && d.region == CurrentRegion && !Met(d.id)) return i;
            }
            return -1;
        }

        /// <summary>入侵挑 AI 的权重：没登场 0；在自己的地盘 ×3；刚登场的两局内 ×2；不连续两次同一个。</summary>
        public static float Weight(int ai, int candidates)
        {
            string id = Protocols.AiId[ai];
            if (!Met(id)) return 0f;
            float w = 1f;
            var d = Get(id);
            if (d != null && d.region == CurrentRegion) w *= 3f;
            if (PlayerPrefs.HasKey(Key(id) + ".run") && Runs - PlayerPrefs.GetInt(Key(id) + ".run") <= 2) w *= 2f;
            if (ai == lastAi && candidates > 1) w = 0f;
            return w;
        }

        public static void Picked(int ai) { lastAi = ai; }
    }
}
