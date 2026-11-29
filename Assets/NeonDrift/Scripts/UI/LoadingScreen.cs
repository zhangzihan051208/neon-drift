using System.Collections;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 开机加载画面：盖在开始页面上面，放加载音乐（loading.wav）。
    /// 意象是零的记忆备份在重启（每次死亡都在回声诊所重启）：「正在恢复备份 #47」+ 一格一格亮起来的进度条。
    /// 真正在等的东西：音效读进内存、开机要用的几首音乐在后台解码完。
    /// 都好了以后至少停留 MinTime 秒（不然一闪而过），然后淡出、开始页面淡入。加载期间菜单不响应输入。
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        /// <summary>加载画面还挡在前面（音乐据此放加载曲，菜单据此不响应输入）。</summary>
        public static bool Active { get; private set; }

        const float MinTime = 2.2f;     // 最少显示多久（秒）
        const float FadeTime = 0.8f;
        const int Blocks = 24;          // 进度条格数

        float t0, shownP, fadeOut = -1f;
        bool sfxDone;
        string step = "Waking up";
        GUIStyle big, small;

        static readonly Color Bg = new Color(0.02f, 0.012f, 0.03f), Pink = new Color(1f, 0.24f, 0.55f);
        static readonly Color Amber = new Color(1f, 0.70f, 0.28f), Dim = new Color(0.55f, 0.52f, 0.52f), Off = new Color(0.16f, 0.12f, 0.16f);

        void Awake()
        {
            Active = true;
            t0 = Time.unscaledTime;
            StartCoroutine(Run());
        }

        /// <summary>真实进度：音效 30%、开机音乐解码 70%。</summary>
        float RealProgress => (sfxDone ? 0.3f : 0f) + 0.7f * Music.PreloadProgress;

        IEnumerator Run()
        {
            yield return null;                                     // 先画出一帧加载画面，再做会卡一下的事
            step = "Loading sound";
            Sfx.Preload();
            sfxDone = true;
            step = "Decoding memories";
            while (Music.PreloadProgress < 1f) yield return null;
            step = "Backup restored";
            while (Time.unscaledTime - t0 < MinTime || shownP < 0.999f) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            Active = false;                                        // 音乐开始交叉到开始页面那首
            Menus.I?.ShowTitle();                                  // 开始页面重新淡入
            fadeOut = 0f;
            while (fadeOut < FadeTime) { fadeOut += Time.unscaledDeltaTime; yield return null; }
            Destroy(this);
        }

        void Update()
        {
            // 显示的进度跟着真实进度走，但不会比「最少显示时间」跑得快，也不会一下子跳满
            float target = Mathf.Min(RealProgress, (Time.unscaledTime - t0) / MinTime);
            shownP = Mathf.MoveTowards(shownP, target, Time.unscaledDeltaTime * 1.2f);
        }

        void OnGUI()
        {
            GUI.depth = -200;                                      // 比菜单（-100）更靠前
            float s = Screen.height / 540f, W = Screen.width, H = Screen.height;
            float a = fadeOut < 0f ? 1f : 1f - Mathf.Clamp01(fadeOut / FadeTime);
            big ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            small ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft };
            big.fontSize = Mathf.RoundToInt(16 * s); small.fontSize = Mathf.RoundToInt(10 * s);

            Fill(new Rect(0, 0, W, H), new Color(Bg.r, Bg.g, Bg.b, a));
            for (float y = 0; y < H; y += 3 * s) Fill(new Rect(0, y, W, 1), new Color(0, 0, 0, 0.18f * a));   // 扫描线

            float t = Time.unscaledTime;
            bool cursor = Mathf.Repeat(t, 1f) < 0.55f;
            Text(new Rect(0, H * 0.42f, W, 26 * s), Loc.T("RESTORING BACKUP #47") + (cursor && shownP < 0.999f ? " _" : "  "), big, Amber, a);

            // 进度条：一格一格亮，正在读的那一格闪
            float bw = 300 * s, gap = 2 * s, cw = (bw - gap * (Blocks - 1)) / Blocks, bh = 8 * s;
            float bx = W / 2f - bw / 2f, by = H * 0.42f + 34 * s;
            int lit = Mathf.FloorToInt(shownP * Blocks + 1e-4f);
            for (int i = 0; i < Blocks; i++)
            {
                Color c = i < lit ? Pink : i == lit && cursor && shownP < 0.999f ? Pink * new Color(1, 1, 1, 0.45f) : Off;
                Fill(new Rect(bx + i * (cw + gap), by, cw, bh), c * new Color(1, 1, 1, a));
            }
            Text(new Rect(bx, by + bh + 6 * s, bw, 16 * s), Loc.T(step) + "…", small, Dim, a);
            Text(new Rect(bx, by + bh + 6 * s, bw, 16 * s), Mathf.RoundToInt(shownP * 100f) + "%",
                 new GUIStyle(small) { alignment = TextAnchor.MiddleRight }, Dim, a);
            Text(new Rect(14 * s, H - 22 * s, 400 * s, 18 * s), Loc.T("Echo Clinic · Reboot #47"), small, Dim * new Color(1, 1, 1, 0.7f), a);
        }

        static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }
        static void Text(Rect r, string text, GUIStyle st, Color c, float a)
        {
            var o = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * a); GUI.Label(r, text, st); GUI.color = o;
        }

        void OnDestroy() { Active = false; }
    }
}
