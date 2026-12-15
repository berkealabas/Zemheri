using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Bütün canavarların ortak kısmı: sunucu yetkili hareket (zemine yapışır, ağaçların etrafından dolaşır),
    /// istemcilerde basit yürüme animasyonu ve ses. Konum NetworkTransform (sunucu) ile paylaşılır.
    /// </summary>
    public abstract class Monster : NetworkBehaviour
    {
        public static readonly List<Monster> All = new();

        [Tooltip("Görsel gövde: yürürken sallanır, eğilir.")]
        public Transform visual;
        public float turnSpeed = 6f;
        public float bodyRadius = 0.6f;

        /// <summary>İstemcilerde animasyon için: 0 duruyor, 1 en hızlı.</summary>
        public NetworkVariable<float> Gait = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Saldırı/atılma anı: görselde öne eğilme.</summary>
        public NetworkVariable<bool> Lunging = new(false);

        protected Vector3 home;
        Vector3 lastPos;
        float animTime;
        Vector3 visualBase;
        float nextStep;
        Quaternion visualBaseRot;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            home = transform.position;
            lastPos = transform.position;
            if (visual != null) { visualBase = visual.localPosition; visualBaseRot = visual.localRotation; }
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        protected static float GroundY(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : p.y;
        }

        /// <summary>Sunucu: hedefe doğru yürü. Önü kapalıysa yana kayarak dolaşır. Hedefe vardıysa true.</summary>
        protected bool MoveTowards(Vector3 target, float speed, float arriveDist = 0.8f)
        {
            if (GameManager.Instance != null) speed *= GameManager.Instance.MonsterSpeedMul; // gece ve zorluğa göre
            var pos = transform.position;
            var to = target - pos; to.y = 0f;
            float dist = to.magnitude;
            if (dist <= arriveDist) { SetGait(0f); return true; }

            var dir = to / dist;
            // Basit engelden kaçınma: önde ağaç/kaya varsa 45°, 90° dene
            if (Blocked(pos, dir))
            {
                foreach (float a in new[] { 45f, -45f, 90f, -90f, 135f, -135f })
                {
                    var d2 = Quaternion.Euler(0, a, 0) * dir;
                    if (!Blocked(pos, d2)) { dir = d2; break; }
                }
            }

            float step = Mathf.Min(speed * Time.deltaTime, dist);
            pos += dir * step;
            pos.y = GroundY(pos);
            transform.position = pos;
            var look = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * turnSpeed);
            SetGait(speed);
            return false;
        }

        bool Blocked(Vector3 pos, Vector3 dir)
        {
            var origin = pos + Vector3.up * 1f;
            if (!Physics.SphereCast(origin, bodyRadius * 0.6f, dir, out var hit, 1.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            // Oyuncular, kütükler ve diğer canavarlar engel sayılmaz
            if (hit.collider.GetComponentInParent<PlayerStats>() != null) return false;
            if (hit.collider.GetComponentInParent<Monster>() != null) return false;
            if (hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic) return false;
            if (hit.collider is TerrainCollider) return false;
            return true;
        }

        protected void SetGait(float speed)
        {
            float g = Mathf.Clamp01(speed / 8f);
            if (Mathf.Abs(Gait.Value - g) > 0.05f) Gait.Value = g;
        }

        protected void FaceTowards(Vector3 target)
        {
            var to = target - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * turnSpeed);
        }

        /// <summary>Canlı ve serbest (kapanda/taşınmada değil) oyuncular.</summary>
        protected static IEnumerable<PlayerStats> FreePlayers()
        {
            foreach (var p in PlayerStats.All)
                if (p != null && p.IsAlive && p.Hold.Value == Restraint.None) yield return p;
        }

        protected virtual void LateUpdate()
        {
            if (visual == null) return;
            // Her istemcide: yürürken iniş-çıkış ve yalpalama; atılırken öne eğilme
            float g = Gait.Value;
            animTime += Time.deltaTime * Mathf.Lerp(2f, 11f, g);
            float bob = Mathf.Abs(Mathf.Sin(animTime)) * 0.12f * g;
            float sway = Mathf.Sin(animTime) * 6f * g;
            float lean = Lunging.Value ? 28f : g * 10f;
            visual.localPosition = visualBase + Vector3.up * bob;
            // Adım tozu
            if (g > 0.25f && Time.time >= nextStep)
            {
                nextStep = Time.time + Mathf.Lerp(0.6f, 0.22f, g);
                FxManager.EmitAt(FxManager.Burst.Dust, transform.position + transform.right * Random.Range(-0.3f, 0.3f) + Vector3.up * 0.1f);
            }
            visual.localRotation = visualBaseRot * Quaternion.Euler(lean, 0f, sway);
        }

        // ---------- Oyunculardan gelen vuruşlar ----------

        /// <summary>Sunucu: bir oyuncu bu canavara vurdu.</summary>
        public virtual void ServerHit(PlayerStats attacker) { }

        [Rpc(SendTo.Everyone)]
        protected void BurstRpc(FxManager.Burst kind, Vector3 position, int count)
        {
            if (kind == FxManager.Burst.RingAir || kind == FxManager.Burst.RingGround) FxManager.EmitAt(kind, position, count);
            else FxManager.Emit(kind, position, count);
            // Yakındaki oyuncunun kamerası titresin
            var me = NetworkManager.LocalClient?.PlayerObject;
            if (me != null && kind == FxManager.Burst.RingAir)
            {
                float d = Vector3.Distance(me.transform.position, position);
                if (d < 16f) me.GetComponent<PlayerController>()?.AddShake(0.3f * (1f - d / 16f));
            }
        }

        [Rpc(SendTo.Everyone)]
        protected void SoundRpc(string id, float volume = 1f)
        {
            GameAudio.Play(id, transform.position + Vector3.up * 1.5f, volume, 0.1f);
        }
    }
}
