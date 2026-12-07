using UnityEditor;

namespace NeonDrift.EditorTools
{
    /// <summary>
    /// 菜单「NEON DRIFT / 自动截图」：进 Play，游戏里的 AutoShot 自动走一遍关键画面并截图到 Screenshots/auto/，走完自动退出 Play。
    /// 标记名要和 AutoShot.EditorFlag 一致（编辑器程序集引用不到游戏代码，所以写两遍）。
    /// </summary>
    static class AutoShotMenu
    {
        [MenuItem("NEON DRIFT/自动截图")]
        static void Run()
        {
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            SessionState.SetBool("NeonDrift.AutoShot", true);
            EditorApplication.isPlaying = true;
        }
    }
}
