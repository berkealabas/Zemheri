using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// "Sessiz Orman" günü: gürültü yapan oyuncuyu kovalayan varlık.
    /// Sunucu hareket ettirir; konum NetworkTransform (sunucu yetkili) ile paylaşılır.
    /// </summary>
    public class NoiseCreature : NetworkBehaviour
    {
        public static readonly List<NoiseCreature> All = new();

        public float speed = 4.6f;
        public float damage = 25f;
        public float hitRange = 1.6f;
        public float hitCooldown = 1.5f;
        public float lifetime = 25f;

        [System.NonSerialized] public PlayerStats target;

        float age;
        float nextHit;

        public static bool IsHunting(PlayerStats p)
        {
            foreach (var c in All) if (c != null && c.target == p) return true;
            return false;
        }

        public override void OnNetworkSpawn() => All.Add(this);
        public override void OnNetworkDespawn() => All.Remove(this);

        void Update()
        {
            if (!IsServer) return;

            age += Time.deltaTime;
            if (age > lifetime || target == null || !target.IsAlive)
            {
                NetworkObject.Despawn(true);
                return;
            }

            var to = target.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;

            if (dist > 0.1f)
            {
                var dir = to / dist;
                transform.position += dir * speed * Time.deltaTime;
                transform.rotation = Quaternion.LookRotation(dir);
            }

            if (dist <= hitRange && Time.time >= nextHit)
            {
                nextHit = Time.time + hitCooldown;
                target.Damage(damage);
            }
        }
    }
}
