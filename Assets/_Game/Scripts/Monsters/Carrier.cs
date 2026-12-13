using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// TAŞIYICI: öldürmez. Kapana yakalanan ya da yere düşen oyuncuyu bulur, sırtına atar ve yavaşça inine götürür.
    /// Sırttaki oyuncu çırpınarak onu yavaşlatır; arkadaşlar 3 kez vurursa oyuncuyu düşürüp kaçar.
    /// İnine varırsa oyuncu kozaya sarılır.
    /// </summary>
    public class Carrier : Monster
    {
        public float roamSpeed = 3.2f;
        public float huntSpeed = 5.2f;
        public float carrySpeed = 1.6f;
        public int hitsToDrop = 2;
        public float stunSeconds = 8f;
        [Tooltip("Kaç metreden av sezebilir")] public float senseRange = 55f;
        [Tooltip("Kapana yakalanan oyuncuya ancak bu kadar saniye sonra yönelir (kurtulma fırsatı)")] public float trappedGrace = 8f;
        [Tooltip("Yere düşene ancak bu kadar saniye sonra yönelir")] public float downedGrace = 4f;
        [Tooltip("Çırpınma bu değere ulaşınca sırttaki oyuncu kurtulur")] public float escapeAt = 14f;
        public float roamRadius = 85f;

        /// <summary>Taşıdığı oyuncunun ClientId'si (yoksa ulong.MaxValue). İstemciler oyuncuyu sırta bu sayede oturtur.</summary>
        public NetworkVariable<ulong> CarryingClient = new(ulong.MaxValue);
        public NetworkVariable<int> Hits = new(0);

        enum State { Roam, Hunt, Carry, Stunned, Guard }
        State state;
        Vector3 goal;
        PlayerStats target;
        float stateTime;
        float struggle;
        float escapeMeter;
        float nextSearch;
        float nextGrowl;

        /// <summary>Taşınan oyuncunun sırtta duracağı nokta.</summary>
        public Vector3 BackPoint => transform.position + Vector3.up * 1.25f - transform.forward * 0.45f;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer) PickRoam();
        }

        void PickRoam()
        {
            var r = Random.insideUnitCircle * roamRadius;
            goal = new Vector3(r.x, 0f, r.y);
            state = State.Roam;
            stateTime = 0f;
            target = null;
        }

        public bool IsTargeting(PlayerStats p) => target == p;

        static bool AnyOtherTargets(Carrier me, PlayerStats p)
        {
            foreach (var m in All) if (m is Carrier c && c != me && c.IsTargeting(p)) return true;
            return false;
        }

        void Update()
        {
            if (!IsServer) return;
            stateTime += Time.deltaTime;
            struggle = Mathf.MoveTowards(struggle, 0f, Time.deltaTime * 1.5f);

            switch (state)
            {
                case State.Roam:
                    if (MoveTowards(goal, roamSpeed) || stateTime > 30f) PickRoam();
                    SearchPrey();
                    break;

                case State.Hunt:
                    if (target == null || !Grabbable(target)) { PickRoam(); break; }
                    if (Time.time > nextGrowl) { nextGrowl = Time.time + 4f; SoundRpc("growl", 0.9f); }
                    if (MoveTowards(target.transform.position, huntSpeed, 1.4f)) Grab(target);
                    break;

                case State.Carry:
                    if (target == null || target.Hold.Value != Restraint.Carried) { EndCarry(); PickRoam(); break; }
                    var den = Den.Nearest(transform.position);
                    if (den == null) { Drop(); break; }
                    // Çırpınma yavaşlatır (en fazla %75)
                    float slow = 1f - Mathf.Min(0.75f, struggle * 0.09f);
                    if (MoveTowards(den.transform.position, carrySpeed * slow, 1.6f))
                    {
                        target.ServerCocoon(den);
                        AnnounceRpc($"{target.DisplayName} kozaya sarıldı! İne gidip kurtarın.");
                        EndCarry();
                        state = State.Guard; stateTime = 0f;
                    }
                    break;

                case State.Stunned:
                    SetGait(0f);
                    transform.Rotate(0f, 200f * Time.deltaTime, 0f);
                    if (stateTime > stunSeconds) { var d = Den.Nearest(transform.position); goal = d != null ? d.transform.position : home; state = State.Roam; stateTime = 0f; }
                    break;

                case State.Guard:
                    SetGait(0f);
                    if (stateTime > 8f) PickRoam();
                    break;
            }
        }

        bool Grabbable(PlayerStats p) =>
            p != null && p.State.Value != PlayerState.Dead && Time.time >= p.GrabImmuneUntil &&
            ((p.Hold.Value == Restraint.Trapped && Time.time - p.HoldSince >= trappedGrace) ||
             (p.Hold.Value == Restraint.None && p.State.Value == PlayerState.Downed && Time.time - p.DownedSince >= downedGrace));

        void SearchPrey()
        {
            if (Time.time < nextSearch) return;
            nextSearch = Time.time + 0.5f;
            PlayerStats best = null; float bestD = senseRange;
            foreach (var p in PlayerStats.All)
            {
                if (!Grabbable(p) || AnyOtherTargets(this, p)) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d < bestD) { bestD = d; best = p; }
            }
            if (best == null) return;
            target = best;
            state = State.Hunt;
            stateTime = 0f;
            SoundRpc("growl", 1f);
        }

        void Grab(PlayerStats p)
        {
            if (!Grabbable(p)) { PickRoam(); return; }
            p.ServerCarry(this);
            CarryingClient.Value = p.OwnerClientId;
            Hits.Value = 0;
            struggle = 0f;
            escapeMeter = 0f;
            state = State.Carry;
            stateTime = 0f;
            AnnounceRpc($"Taşıyıcı {p.DisplayName} oyuncusunu kaptı! Peşine düşün, vurun!");
            BurstRpc(FxManager.Burst.Dust, p.transform.position + Vector3.up * 0.3f, 12);
            SoundRpc("growl", 1f);
        }

        void EndCarry()
        {
            CarryingClient.Value = ulong.MaxValue;
            Hits.Value = 0;
            target = null;
        }

        void Drop()
        {
            if (target != null && target.Hold.Value == Restraint.Carried)
                target.ServerDropFromCarrier(transform.position + transform.forward * 1.2f);
            EndCarry();
            state = State.Stunned;
            stateTime = 0f;
            SoundRpc("shriek", 1f);
        }

        /// <summary>Sunucu: sırttaki oyuncu çırpındı.</summary>
        /// <summary>Sunucu: sırttaki oyuncu çırpındı. strength = oyuncunun dayanıklılık oranı.</summary>
        public void ServerStruggle(float strength)
        {
            if (state != State.Carry) return;
            struggle = Mathf.Min(10f, struggle + strength);
            escapeMeter += strength;
            if (escapeMeter >= escapeAt && target != null)
            {
                AnnounceRpc($"{target.DisplayName} çırpınarak kurtuldu!");
                Drop();
            }
        }

        public override void ServerHit(PlayerStats attacker)
        {
            if (state == State.Stunned) return;
            HitFxRpc();
            if (state == State.Carry)
            {
                Hits.Value++;
                if (Hits.Value >= hitsToDrop)
                {
                    AnnounceRpc($"{target?.DisplayName} kurtuldu!");
                    Drop();
                }
            }
            else
            {
                // Taşımıyorken vurulursa sersemleyip kaçar
                state = State.Stunned; stateTime = stunSeconds * 0.5f;
            }
        }

        [Rpc(SendTo.Everyone)]
        void HitFxRpc()
        {
            FxManager.Emit(FxManager.Burst.Dust, transform.position + Vector3.up * 1.4f, 6);
            FxManager.Emit(FxManager.Burst.Blood, transform.position + Vector3.up * 1.5f, 16);
            FxManager.Emit(FxManager.Burst.Leaves, transform.position + Vector3.up * 1.8f, 8); // yosun
            GameAudio.Play("chop", transform.position + Vector3.up * 1.4f, 1f);
            if (visual != null) FxManager.Shake(visual, 8f, 0.25f);
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message) => GameHUD.Toast(message);
    }
}
