using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Kamp ateşi ve meşale. Karanlık gecede bu alanın içi güvenlidir.</summary>
    public class LightSource : MonoBehaviour
    {
        public static readonly List<LightSource> All = new();
        public float radius = 7f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static bool IsLit(Vector3 pos)
        {
            foreach (var l in All)
            {
                var a = l.transform.position; a.y = 0;
                var b = pos; b.y = 0;
                if (Vector3.Distance(a, b) <= l.radius) return true;
            }
            return false;
        }
    }
}
