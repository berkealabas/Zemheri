using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Kamp yanındaki odun yığını. Buraya bırakılan kütükler depoya odun olarak eklenir.</summary>
    public class WoodPile : MonoBehaviour
    {
        public static readonly List<WoodPile> All = new();
        public float radius = 2.8f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static WoodPile Near(Vector3 pos)
        {
            foreach (var w in All)
            {
                var a = w.transform.position; a.y = 0f;
                var b = pos; b.y = 0f;
                if (Vector3.Distance(a, b) <= w.radius) return w;
            }
            return null;
        }
    }
}
