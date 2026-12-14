using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Çalılar ve bitkiler: içinden bakılamayan saklanma yerleri. Fizik çarpıştırıcıları yok,
    /// canavarların görüş çizgisi bunlara ayrıca bakar. Çömelen oyuncu çalının içinde ya da arkasında görünmez.
    /// </summary>
    public static class Concealment
    {
        struct Spot { public Vector2 c; public float r, top; }
        static List<Spot> spots;
        static string builtScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { spots = null; builtScene = null; }

        static bool IsCover(string n) =>
            n.StartsWith("Bush") || n.StartsWith("BerryBush") || n.StartsWith("Plant");

        static void Ensure()
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            if (spots != null && builtScene == sc) return;
            builtScene = sc;
            spots = new List<Spot>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!IsCover(t.name)) continue;
                if (t.parent != null && IsCover(t.parent.name)) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                float r = Mathf.Max(0.45f, Mathf.Min(b.extents.x, b.extents.z) * 0.95f);
                if (b.size.y < 0.5f) continue; // çok alçak bitki saklamaz
                // Yapraklar görselden biraz daha kalın sayılır: çömelen bir insanı örtecek kadar
                var ter = Terrain.activeTerrain;
                float ground = ter != null ? ter.SampleHeight(b.center) + ter.transform.position.y : b.min.y;
                if (b.max.y - ground < 0.45f) continue;
                float top = Mathf.Max(b.max.y + 0.15f, ground + 1.0f);
                spots.Add(new Spot { c = new Vector2(b.center.x, b.center.z), r = r, top = top });
            }
        }

        public static int Count { get { Ensure(); return spots.Count; } }

        /// <summary>a'dan b'ye bakış bir çalının yapraklarından geçiyor mu?</summary>
        public static bool Blocks(Vector3 a, Vector3 b)
        {
            Ensure();
            var a2 = new Vector2(a.x, a.z); var d2 = new Vector2(b.x - a.x, b.z - a.z);
            float len2 = d2.sqrMagnitude;
            if (len2 < 0.0001f) return false;
            float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x), minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);
            foreach (var s in spots)
            {
                if (s.c.x < minX - s.r || s.c.x > maxX + s.r || s.c.y < minZ - s.r || s.c.y > maxZ + s.r) continue;
                float t = Vector2.Dot(s.c - a2, d2) / len2;
                if (t < 0.05f) continue; // canavarın kendi dibindeki çalı görüşü kapatmasın
                t = Mathf.Min(t, 1f);
                if ((a2 + d2 * t - s.c).sqrMagnitude > s.r * s.r) continue;
                float y = Mathf.Lerp(a.y, b.y, t);
                if (y < s.top) return true;
            }
            return false;
        }

        /// <summary>Ayak pozisyonu bir çalının içinde mi (HUD'daki "SAKLANIYORSUN" için)?</summary>
        public static bool InCover(Vector3 feet)
        {
            Ensure();
            var p = new Vector2(feet.x, feet.z);
            foreach (var s in spots)
                if ((p - s.c).sqrMagnitude < (s.r + 0.2f) * (s.r + 0.2f) && feet.y + 0.9f < s.top + 0.1f) return true;
            return false;
        }
    }
}
