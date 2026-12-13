using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Taşıyıcı'nın ini. Kozaya sarılan oyuncular burada bekletilir.</summary>
    public class Den : MonoBehaviour
    {
        public static readonly List<Den> All = new();
        public float slotRadius = 2.2f;
        int next;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static Den Nearest(Vector3 pos)
        {
            Den best = null; float bd = float.MaxValue;
            foreach (var d in All)
            {
                float dist = (d.transform.position - pos).sqrMagnitude;
                if (dist < bd) { bd = dist; best = d; }
            }
            return best;
        }

        /// <summary>Bir sonraki kozanın duracağı yer (inin çevresinde sırayla).</summary>
        public Vector3 NextSlot()
        {
            float a = next++ * 2.1f;
            var p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * slotRadius;
            var t = Terrain.activeTerrain;
            if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
            return p;
        }
    }
}
