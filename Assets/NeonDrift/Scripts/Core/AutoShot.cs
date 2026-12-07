using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonDrift
{
    /// <summary>
    /// 截图，给不开编辑器的协作者（包括 Claude）看画面用。图存在项目根目录的 Screenshots/（不提交到 Git）。
    ///   随时按 F12：截当前画面到 Screenshots/，文件名带时间。
///   编辑器 / 开发版：Ctrl+1…6 预览六个 AI 的登场剧情，Ctrl+0 清空登场记录。
    ///   自动截图：编辑器菜单「NEON DRIFT / 自动截图」，或打包版加启动参数 -autoshot。
    ///     自动走一遍：开始页面 → 第一间房 → 每个 AI 的协议选择页面（隔一秒截两张，看立绘动没动）→ 义体诊所选择页面，
    ///     存到 Screenshots/auto/，同时写 report.txt（截了哪些、这期间的报错、帧率），走完自动退出 Play。
    /// </summary>
    public class AutoShot : MonoBehaviour
    {
#if UNITY_EDITOR
        public const string EditorFlag = "NeonDrift.AutoShot";            // 编辑器菜单设这个标记再进 Play
#endif
        static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));

        readonly List<string> shots = new List<string>();
        readonly List<string> errors = new List<string>();
        int frames; float frameTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = new GameObject("[AutoShot]").AddComponent<AutoShot>();
            DontDestroyOnLoad(a.gameObject);
            bool auto = System.Environment.GetCommandLineArgs().Contains("-autoshot");
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(EditorFlag, false)) { auto = true; UnityEditor.SessionState.SetBool(EditorFlag, false); }
#endif
            if (auto) a.StartCoroutine(a.Run());
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f12Key.wasPressedThisFrame) StartCoroutine(Shot(Path.Combine(Root, $"shot_{System.DateTime.Now:yyyyMMdd_HHmmss}.png")));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 调试：Ctrl+1…6 预览六个 AI 的登场剧情（按出场顺序），Ctrl+0 清空登场记录
            if (kb != null && kb.ctrlKey.isPressed && !DialogueScene.Blocking)
            {
                string[] order = { "doorman", "mirror", "forgeheart", "nihime", "serpent", "timeslit" };
                for (int i = 0; i < order.Length; i++)
                    if (kb[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) DialogueScene.PlayDebut(order[i], null);
                if (kb.digit0Key.wasPressedThisFrame) { AiDebut.ResetAll(); GreyboxHUD.Message("AI debut records cleared", 2f); }
            }
#endif
            frames++; frameTime += Time.unscaledDeltaTime;
        }

        IEnumerator Shot(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return null; yield return null;                       // 截图在帧尾写盘，多等两帧
            shots.Add(Path.GetFileName(path));
        }

        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }   // 选择页面打开时 timeScale = 0

        IEnumerator Run()
        {
            string dir = Path.Combine(Root, "auto");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir)) File.Delete(f);   // 只留这一次的结果
            Application.logMessageReceived += OnLog;
            frames = 0; frameTime = 0f;

            float t0 = Time.realtimeSinceStartup;
            while ((GameRoot.I == null || Menus.I == null || LoadingScreen.Active) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return Wait(1.5f);
            yield return Shot(Path.Combine(dir, "01_title.png"));

            Menus.I.Close();
            GameRoot.I.ShowIntro();
            yield return Wait(2f);
            yield return Shot(Path.Combine(dir, "02_room1.png"));

            for (int ai = 0; ai < Protocols.AiId.Length; ai++)
            {
                var opts = Protocols.All.Where(b => b.ai == ai).Take(3).ToList();
                yield return Choice(dir, $"1{ai}_{Protocols.AiId[ai]}", opts, ai);
            }
            var p = GameRoot.I.Player;
            yield return Choice(dir, "20_clinic", Buffs.Roll(new System.Random(1), 3, p, true, BuffGroup.Defense, BuffGroup.Weapon), -1);

            Application.logMessageReceived -= OnLog;
            WriteReport(dir);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        IEnumerator Choice(string dir, string name, List<BuffDef> opts, int ai)
        {
            ChoiceMenu.Show(opts, ai, null);
            yield return Wait(0.9f);                                    // 等海报和卡片滑进来
            yield return Shot(Path.Combine(dir, name + "_a.png"));
            yield return Wait(1.1f);                                    // 隔一秒再截，对比立绘有没有动
            yield return Shot(Path.Combine(dir, name + "_b.png"));
            ChoiceMenu.Dismiss();
            yield return Wait(0.4f);
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add($"{type}: {msg}\n{stack}");
        }

        void WriteReport(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# 自动截图 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"分辨率 {Screen.width}x{Screen.height}，平均帧率 {(frameTime > 0 ? frames / frameTime : 0):F0}");
            sb.AppendLine($"## 截图（{shots.Count}）");
            foreach (var s in shots) sb.AppendLine(s);
            sb.AppendLine($"## 报错（{errors.Count}）");
            foreach (var e in errors) sb.AppendLine(e);
            File.WriteAllText(Path.Combine(dir, "report.txt"), sb.ToString(), Encoding.UTF8);
        }
    }
}
