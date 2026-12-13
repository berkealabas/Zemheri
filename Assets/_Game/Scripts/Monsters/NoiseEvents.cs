using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Sunucu tarafı ses olayları: kapan şakırtısı, çığlık, balta, çan.
    /// Canavarlar (özellikle Dinleyen) bunları duyar. Oyuncu adımları ayrıca
    /// PlayerController.Noise üzerinden sürekli okunur.
    /// </summary>
    public static class NoiseEvents
    {
        public struct Sound
        {
            public Vector3 position;
            public float radius;
            public float time;
            public PlayerStats source;
            public long seq;
        }

        static long nextSeq = 1;
        /// <summary>Şimdiye kadar çıkan son sesin sıra numarası.</summary>
        public static long LastSeq => nextSeq - 1;

        static readonly List<Sound> recent = new();

        public static IReadOnlyList<Sound> Recent => recent;

        /// <summary>Sunucu: bir ses çıkar. radius = kaç metreden duyulur.</summary>
        public static void Emit(Vector3 position, float radius, PlayerStats source = null)
        {
            recent.Add(new Sound { position = position, radius = radius, time = Time.time, source = source, seq = nextSeq++ });
            if (recent.Count > 64) recent.RemoveAt(0);
        }

        public static void Clear() => recent.Clear();

        /// <summary>Oyuncu adımlarının duyulma mesafesi (koşu ~20 m, yürüyüş ~6 m, eğilme ~1.5 m).</summary>
        public static float FootstepRadius(PlayerStats p)
        {
            var c = p != null ? p.GetComponent<PlayerController>() : null;
            if (c == null) return 0f;
            return c.Noise.Value * 20f;
        }
    }
}
