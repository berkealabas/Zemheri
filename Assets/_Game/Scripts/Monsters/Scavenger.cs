using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// LEŞÇİ: ip tuzağına asılan ya da çukura düşen oyuncunun kokusunu alıp topraktan çıkar.
    /// Oyuncunun süresi (HoldTimeLeft) azaldıkça ona yaklaşır; süre bitince onu öldürür.
    /// Oyuncu kurtulursa (kendi mini oyunuyla ya da arkadaşı indirirse) toprağa geri gömülür.
    /// Arkadaşlar ona vurursa geri çekilir ve oyuncuya birkaç saniye kazandırır.
    /// </summary>
    public class Scavenger : Monster
    {
        public float startDistance = 14f;
        public float killReach = 1.4f;
        [Tooltip("Her vuruşta kurbanın süresine eklenen saniye")] public float hitBonus = 4f;

        PlayerStats target;
        public PlayerStats Target => target;
        float total;
        Vector3 dir;
        float leaveAt = -1f;
        float nextGrowl;
        bool struck;

        public void ServerInit(PlayerStats p, float totalTime)
        {
            target = p;
            total = Mathf.Max(1f, totalTime);
            var r = Random.insideUnitCircle.normalized;
            dir = new Vector3(r.x, 0f, r.y);
            var pos = p.transform.position + dir * startDistance;
            pos.y = GroundY(pos);
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(-dir);
            nextGrowl = Time.time + 2f;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                BurstRpc(FxManager.Burst.Dust, transform.position + Vector3.up * 0.3f, 30);
                BurstRpc(FxManager.Burst.RingGround, transform.position + Vector3.up * 0.05f, 1);
                SoundRpc("growl", 1f);
            }
        }

        bool StillHeld => target != null && target.IsSpawned && target.IsAlive &&
                          (target.Hold.Value == Restraint.Hanging || target.Hold.Value == Restraint.InPit);

        void Update()
        {
            if (!IsServer) return;

            if (leaveAt >= 0f)
            {
                // Toprağa gömülerek kaybolur
                SetGait(0f);
                transform.position += Vector3.down * 1.4f * Time.deltaTime;
                if (Time.time - leaveAt > 1.6f && NetworkObject.IsSpawned) NetworkObject.Despawn(true);
                return;
            }

            if (!StillHeld)
            {
                bool killed = target != null && target.State.Value == PlayerState.Dead;
                if (killed && !struck)
                {
                    struck = true;
                    BurstRpc(FxManager.Burst.Blood, target.transform.position + Vector3.up * 1.2f, 35);
                    SoundRpc("shriek", 1f);
                    leaveAt = Time.time + 1.2f; // biraz bekleyip gömülür
                    return;
                }
                SoundRpc("growl", 0.5f);
                BurstRpc(FxManager.Burst.Dust, transform.position + Vector3.up * 0.3f, 20);
                leaveAt = Time.time;
                return;
            }

            float frac = Mathf.Clamp01(target.HoldTimeLeft.Value / total);
            float desired = Mathf.Lerp(killReach, startDistance, frac);
            var tp = target.transform.position; tp.y = GroundY(tp);
            var want = tp + dir * desired; want.y = GroundY(want);
            MoveTowards(want, 5f, 0.25f);
            FaceTowards(tp);
            Lunging.Value = frac < 0.2f;

            if (Time.time >= nextGrowl)
            {
                nextGrowl = Time.time + Mathf.Lerp(1.5f, 5f, frac);
                SoundRpc(frac < 0.3f ? "shriek" : "growl", frac < 0.3f ? 0.6f : 0.8f);
            }
        }

        public override void ServerHit(PlayerStats attacker)
        {
            if (!StillHeld) return;
            target.ServerAddHoldTime(hitBonus, total);
            BurstRpc(FxManager.Burst.Blood, transform.position + Vector3.up * 0.9f, 14);
            SoundRpc("shriek", 0.9f);
            // Geri sıçrar
            var back = transform.position - transform.forward * 1.5f; back.y = GroundY(back);
            transform.position = back;
        }
    }
}
