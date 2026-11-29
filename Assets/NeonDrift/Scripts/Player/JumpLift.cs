using System.Collections.Generic;
using UnityEngine;

namespace NeonDrift
{
    /// <summary>
    /// 跳跃时把人物「抬离地面」：根物体（碰撞体、Y 排序）留在地上，只把所有子物体（身体图、武器、火苗）往上挪 Height。
    /// 影子（GroundShadow）不是子物体，留在地上，按 Height 变小变淡。
    /// 在所有人的 LateUpdate 之后抬起来、下一帧所有人的 Update 之前放回去，所以别的代码照常按「没跳」的位置算，不用管跳跃。
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public class JumpLift : MonoBehaviour
    {
        /// <summary>离地多高（世界单位）。</summary>
        public float Height;
        readonly List<Transform> lifted = new List<Transform>();
        float applied;

        public static JumpLift Of(Transform t)
        {
            var j = t.GetComponent<JumpLift>();
            if (j != null) return j;
            j = t.gameObject.AddComponent<JumpLift>();
            t.gameObject.AddComponent<JumpLiftApply>().lift = j;
            return j;
        }

        void Update() => Restore();
        void OnDisable() => Restore();

        internal void Apply()
        {
            Restore();
            if (Height <= 0.001f) return;
            applied = Height;
            foreach (Transform c in transform) { c.localPosition += Vector3.up * applied; lifted.Add(c); }
        }

        void Restore()
        {
            foreach (var c in lifted) if (c != null) c.localPosition -= Vector3.up * applied;
            lifted.Clear();
            applied = 0f;
        }
    }

    /// <summary>JumpLift 的另一半：放在所有 LateUpdate 的最后把子物体抬起来。</summary>
    [DefaultExecutionOrder(10000)]
    public class JumpLiftApply : MonoBehaviour
    {
        internal JumpLift lift;
        void LateUpdate() { if (lift != null) lift.Apply(); }
    }
}
