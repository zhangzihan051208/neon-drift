using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace NeonDrift
{
    /// <summary>960×540 像素完美摄像机：跟随玩家、略微偏向瞄准方向、震屏、限制在房间范围内。</summary>
    public class CameraRig : MonoBehaviour
    {
        public const int RefW = 960, RefH = 540;

        public static CameraRig I { get; private set; }

        [Tooltip("跟随平滑时间（秒）")] public float smooth = 0.12f;
        [Tooltip("镜头往瞄准方向偏移的比例")] public float aimLead = 0.18f;
        [Tooltip("偏移上限（单位）")] public float maxLead = 2.5f;

        Camera cam;
        Transform target;
        Rect bounds;
        Vector3 vel;
        float shake;
        Vector2 kick;           // 打击时镜头顺着攻击方向顶一下，很快回来
        Vector3 smoothPos;      // 没取整的镜头位置；平滑跟随用它算，显示时再对齐到像素格

        public static void Setup()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.allowHDR = true;                 // 发光层亮度超过 1，泛光靠它分辨
            cam.orthographicSize = RefH / 2f / Sprites.PPU;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;      // 平台外面由 Backdrop 画（天空、雾、楼群、水面、巨柱），这里只是兜底
            // 前后顺序相同的东西按画面高低排（越靠上越靠后）。默认按离镜头远近排，
            // 2D 里大家一样远，谁在前每帧都可能变，护栏、桩子就会忽明忽暗
            cam.transparencySortMode = TransparencySortMode.CustomAxis;
            cam.transparencySortAxis = new Vector3(0f, 1f, 0f);

            var ppc = cam.GetComponent<PixelPerfectCamera>();
            if (ppc == null) ppc = cam.gameObject.AddComponent<PixelPerfectCamera>();
            ppc.assetsPPU = Sprites.PPU;
            ppc.refResolutionX = RefW;
            ppc.refResolutionY = RefH;
            ppc.gridSnapping = PixelPerfectCamera.GridSnapping.None;
            ppc.cropFrame = PixelPerfectCamera.CropFrame.None;

            I = cam.GetComponent<CameraRig>();
            if (I == null) I = cam.gameObject.AddComponent<CameraRig>();
            I.cam = cam;
        }

        /// <summary>镜头能去的范围（当前房间），背景视差以它的中心为锚点。</summary>
        public Rect Bounds => bounds;

        public void SetTarget(Transform t, Rect roomBounds)
        {
            target = t;
            bounds = roomBounds;
            var p = Clamp(t.position);
            transform.position = new Vector3(p.x, p.y, -10f);
            vel = Vector3.zero;
            smoothPos = transform.position;
        }

        internal static void ClearImpulse()
        {
            if (I == null) return;
            I.shake = 0f;
            I.kick = Vector2.zero;
        }

        public static void Shake(float amount)
        {
            if (I != null && !Menus.Blocking && Time.timeScale > 0f) I.shake = Mathf.Max(I.shake, amount * GameSettings.ShakeGain);
        }

        /// <summary>镜头顺着 dir 顶一下（amount 世界单位，0.1 ≈ 3 像素），比随机抖动更有「打中了」的方向感。</summary>
        public static void Kick(Vector2 dir, float amount)
        {
            if (I == null || Menus.Blocking || Time.timeScale <= 0f || dir.sqrMagnitude < 1e-4f) return;
            var k = dir.normalized * amount * GameSettings.ShakeGain;
            if (k.sqrMagnitude > I.kick.sqrMagnitude) I.kick = k;
        }

        void LateUpdate()
        {
            if (Menus.Blocking || Time.timeScale <= 0f || GameSettings.ShakeGain <= 0f) ClearImpulse();
            if (target == null) return;
            Vector2 goal = target.position;
            var pc = target.GetComponent<PlayerController>();
            if (pc != null) goal += Vector2.up * 0.9f + Vector2.ClampMagnitude(pc.AimPoint - (Vector2)target.position, maxLead / aimLead) * aimLead;      // 镜头对准人物腰部而不是脚底
            goal = Clamp(goal);
            smoothPos = Vector3.SmoothDamp(smoothPos, new Vector3(goal.x, goal.y, -10f), ref vel, smooth, Mathf.Infinity, Time.unscaledDeltaTime);
            var p = smoothPos;
            if (shake > 0.001f)
            {
                p += (Vector3)(Random.insideUnitCircle * shake);
                shake = Mathf.MoveTowards(shake, 0f, Time.unscaledDeltaTime * 2.5f);
            }
            if (kick.sqrMagnitude > 1e-6f)
            {
                p += (Vector3)kick;
                kick *= Mathf.Exp(-Time.unscaledDeltaTime * 22f);
                if (kick.sqrMagnitude < 1e-6f) kick = Vector2.zero;
            }
            // 对齐到像素格：镜头停在半个像素上时，护栏这类 3–4 像素的细线会忽粗忽细地闪
            float u = 1f / Sprites.PPU;
            if (shake <= 0.001f) p = new Vector3(Mathf.Round(p.x / u) * u, Mathf.Round(p.y / u) * u, p.z);
            transform.position = p;
        }

        Vector2 Clamp(Vector2 p)
        {
            float hw = RefW / 2f / Sprites.PPU, hh = RefH / 2f / Sprites.PPU;
            float x = bounds.width <= hw * 2 ? bounds.center.x : Mathf.Clamp(p.x, bounds.xMin + hw, bounds.xMax - hw);
            float y = bounds.height <= hh * 2 ? bounds.center.y : Mathf.Clamp(p.y, bounds.yMin + hh, bounds.yMax - hh);
            return new Vector2(x, y);
        }

        public Vector2 MouseWorld()
        {
            var m = Mouse.current;
            if (m == null || cam == null) return transform.position;
            Vector3 sp = m.position.ReadValue();
            sp.z = -cam.transform.position.z;
            return cam.ScreenToWorldPoint(sp);
        }
    }
}
