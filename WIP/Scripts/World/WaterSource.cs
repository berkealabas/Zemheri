using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Gölet. Kural "su kaynakları kurudu" demiyorsa buradan su alınır.</summary>
    public class WaterSource : MonoBehaviour
    {
        public static readonly List<WaterSource> All = new();
        public float radius = 4f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static bool AnyNear(Vector3 pos, float extra = 2f)
        {
            foreach (var w in All)
                if (Vector3.Distance(w.transform.position, pos) <= w.radius + extra) return true;
            return false;
        }
    }
}
