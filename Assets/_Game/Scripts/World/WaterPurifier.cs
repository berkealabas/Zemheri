using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Zamanla temiz su biriktirir. E ile içindeki su depoya alınır.</summary>
    public class WaterPurifier : NetworkBehaviour
    {
        public float secondsPerWater = 15f;
        public int capacity = 6;

        public NetworkVariable<int> Stored = new(0);

        float timer;
        Structure structure;

        void Awake() => structure = GetComponent<Structure>();

        public bool Ready => structure == null || structure.IsComplete;

        void Update()
        {
            if (!IsServer || GameManager.Instance == null || !GameManager.Instance.IsPlaying) return;
            if (structure != null && !structure.IsComplete) return;
            if (Stored.Value >= capacity) { timer = 0; return; }
            timer += Time.deltaTime;
            if (timer >= secondsPerWater)
            {
                timer = 0;
                Stored.Value++;
            }
        }

        /// <summary>Sunucu: biriken suyu boşaltır, miktarı döner.</summary>
        public int Collect()
        {
            int n = Stored.Value;
            Stored.Value = 0;
            return n;
        }
    }
}
