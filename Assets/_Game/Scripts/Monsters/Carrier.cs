using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// TAŞIYICI: öldürmez, kaçırır. Ormanda dolaşır; bir oyuncuyu GÖRÜNCE (görüş açısı + arada ağaç yoksa)
    /// kükreyip üstüne koşar. Yakalarsa sırtına atar ve yavaşça inine götürür; inde oyuncu kozaya sarılır.
    /// Yürüyüşten biraz, koşudan çok yavaş: koşarak ya da ağaç arkasına saklanarak kaçılır; eğilen oyuncuyu daha yakından görür.
    /// Sırttaki oyuncu çırpınarak onu yavaşlatır (dayanıklılık harcar); kurtarmak için arkadaşlar 2 kez vurmalı.
    /// Yere düşmüş, asılı ya da çukurdaki oyuncuyla uğraşmaz.
    /// </summary>
    public class Carrier : Monster
    {
        public float roamSpeed = 2.6f;
        public float chaseSpeed = 4.8f;
        public float carrySpeed = 1.6f;
        public int hitsToDrop = 2;
        public float stunSeconds = 8f;
        public float roamRadius = 85f;
        [Tooltip("Görüş mesafesi (eğilen oyuncu için yarısı)")] public float sightRange = 22f;
        [Tooltip("Görüş konisinin yarı açısı")] public float sightAngle = 65f;
        [Tooltip("Bu yakındakini her yönde fark eder")] public float closeSense = 2.5f;
        public float grabRange = 1.5f;
        [Tooltip("Gördükten sonra kükreyip duraksadığı süre (kaçma fırsatı)")] public float spotPause = 0.5f;
        [Tooltip("Gözden kaybedince peşinden gitmeyi bırakmadan önce")] public float loseAfter = 1.5f;
        [Tooltip("Tek başına oynarken: çırpınma bu değere ulaşınca sırttaki oyuncu kurtulur (takımda kurtulamaz, arkadaşlar vurmalı)")] public float escapeAt = 14f;

        public NetworkVariable<ulong> CarryingClient = new(ulong.MaxValue);
        public NetworkVariable<int> Hits = new(0);

        enum State { Roam, Spotted, Chase, Search, Carry, Stunned, Guard }
        State state;
        Vector3 goal, lastSeen;
        PlayerStats target;
        float searchArrived = -1f;
        float stateTime, lastSeenTime, struggle, escapeMeter, nextLook, nextGrowl;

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
            Lunging.Value = false;
        }

        public bool IsTargeting(PlayerStats p) => target == p;

        /// <summary>Kapılabilir mi: ayakta (ya da ayı kapanında), serbest, yakın zamanda kurtulmamış.</summary>
        bool Grabbable(PlayerStats p) =>
            p != null && p.IsAlive && Time.time >= p.GrabImmuneUntil &&
            (p.Hold.Value == Restraint.None || p.Hold.Value == Restraint.Trapped);

        bool TakenByOther(PlayerStats p)
        {
            foreach (var m in All) if (m is Carrier c && c != this && c.IsTargeting(p)) return true;
            return false;
        }

        /// <summary>
        /// Oyuncuyu görüyor mu? Vücudun 4 noktasına (baş, göğüs, iki omuz) bakar; en az 2'si açıkta olmalı.
        /// Ağaç gövdesi, kaya ve tepe görüşü keser; çalı ve bitkiler de (Concealment) — çömelen oyuncu çalının
        /// içinde/arkasında görünmez. Çok yakına (dibine) gelmişse yine fark eder.
        /// </summary>
        bool CanSee(PlayerStats p)
        {
            var eye = transform.position + Vector3.up * 1.8f;
            var ctrl = p.GetComponent<PlayerController>();
            bool crouch = ctrl != null && ctrl.IsCrouching;
            var feet = p.transform.position;
            var chest = feet + Vector3.up * (crouch ? 0.55f : 1.05f);
            var to = chest - eye;
            float dist = to.magnitude;
            bool lit = ctrl != null && ctrl.FlashlightOn.Value;
            bool inBush = crouch && !lit && Concealment.InCover(feet); // fener açıkken çalı seni saklamaz
            if (dist < (inBush ? 0.8f : 1.3f)) return true; // burnunun dibinde
            if (inBush) return false; // çalının içinde eğilmiş: "SAKLANIYORSUN" yazıyorsa gerçekten görünmez
            float range = (crouch ? sightRange * 0.5f : sightRange) * (lit ? 1.8f : 1f);
            if (dist > range) return false;
            if (dist > closeSense)
            {
                var flat = to; flat.y = 0f;
                if (Vector3.Angle(transform.forward, flat) > sightAngle) return false;
            }
            var side = Vector3.Cross(Vector3.up, to / dist).normalized * 0.28f;
            int visible = 0;
            bool head = Clear(eye, feet + Vector3.up * (crouch ? 0.8f : 1.55f));
            if (head && !crouch) return true; // ayakta: kafası görünüyorsa yeter
            if (head) visible++;
            if (Clear(eye, chest)) visible++;
            if (visible == 0 && dist > closeSense) return false;
            if (Clear(eye, chest + side)) visible++;
            if (visible < 2 && Clear(eye, chest - side)) visible++;
            return visible >= 2;
        }

        static bool Clear(Vector3 eye, Vector3 point)
        {
            var to = point - eye;
            float dist = to.magnitude;
            foreach (var h in Physics.RaycastAll(eye, to / dist, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is TerrainCollider) return false; // tepe arkası
                if (h.collider.GetComponentInParent<PlayerStats>() != null || h.collider.GetComponentInParent<Monster>() != null) continue;
                if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
                return false; // ağaç/kaya arkasında
            }
            return !Concealment.Blocks(eye, point); // çalı/bitki yaprakları
        }

        PlayerStats LookForPrey()
        {
            PlayerStats best = null; float bd = float.MaxValue;
            foreach (var p in PlayerStats.All)
            {
                if (!Grabbable(p) || TakenByOther(p) || !CanSee(p)) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        // TEPEGÖZ: fener tek gözüne tutulursa kör olur (Basat efsanesi)
        [Tooltip("Gözün yerden yüksekliği (model)")] public float eyeHeight = 2.5f;
        public float blindAfter = 1.5f;
        public float blindRange = 22f;
        float eyeLit, blindCooldownUntil;

        void TickEye()
        {
            if (state == State.Stunned || Time.time < blindCooldownUntil) { eyeLit = 0f; return; }
            var eye = transform.position + Vector3.up * eyeHeight + transform.forward * 0.4f;
            bool lit = false;
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive || p.Hold.Value != Restraint.None) continue;
                var c = p.GetComponent<PlayerController>();
                if (c == null || !c.FlashlightOn.Value) continue;
                var from = c.EyePosition;
                var to = eye - from;
                if (to.magnitude > blindRange) continue;
                if (Vector3.Angle(c.LookDir.Value, to) > 11f) continue;           // fener tam göze tutulmalı
                if (Vector3.Angle(transform.forward, -to) > 80f) continue;          // gözü sana dönük olmalı
                if (!Clear(from, eye)) continue;
                lit = true; break;
            }
            eyeLit = lit ? eyeLit + Time.deltaTime : Mathf.Max(0f, eyeLit - Time.deltaTime * 0.5f);
            if (eyeLit >= blindAfter)
            {
                eyeLit = 0f;
                blindCooldownUntil = Time.time + 14f;
                bool wasCarrying = state == State.Carry;
                AnnounceRpc(wasCarrying ? "Tepegöz'ün gözü kör oldu! Arkadaşınızı bıraktı — KAÇIN!" : "Tepegöz'ün gözü kör oldu! Birkaç saniyeniz var!");
                BurstRpc(FxManager.Burst.RingAir, eye, 1);
                if (wasCarrying) Drop();
                else { target = null; Lunging.Value = false; state = State.Stunned; stateTime = 0f; SoundRpc("shriek", 1f); }
            }
        }

        void Update()
        {
            if (!IsServer) return;
            stateTime += Time.deltaTime;
            struggle = Mathf.MoveTowards(struggle, 0f, Time.deltaTime * 1.5f);
            TickEye();

            switch (state)
            {
                case State.Roam:
                case State.Search:
                    if (state == State.Roam)
                    {
                        if (MoveTowards(goal, roamSpeed) || stateTime > 30f) PickRoam();
                    }
                    else
                    {
                        // Son gördüğü yere gider, orada birkaç saniye dönüp etrafa bakar, sonra vazgeçer
                        if (searchArrived < 0f && (MoveTowards(goal, roamSpeed * 1.3f) || stateTime > 6f)) searchArrived = stateTime;
                        if (searchArrived >= 0f)
                        {
                            SetGait(0f);
                            transform.Rotate(0f, 70f * Time.deltaTime, 0f);
                            if (stateTime - searchArrived > 3.5f) { SoundRpc("growl", 0.5f); PickRoam(); }
                        }
                    }
                    if (Time.time >= nextLook)
                    {
                        nextLook = Time.time + 0.2f;
                        var p = LookForPrey();
                        if (p != null) Spot(p);
                    }
                    break;

                case State.Spotted:
                    SetGait(0f);
                    if (target == null || !Grabbable(target)) { PickRoam(); break; }
                    FaceTowards(target.transform.position);
                    if (stateTime >= spotPause) { state = State.Chase; stateTime = 0f; Lunging.Value = true; }
                    break;

                case State.Chase:
                    if (target == null || !Grabbable(target)) { PickRoam(); break; }
                    if (Time.time >= nextLook)
                    {
                        nextLook = Time.time + 0.15f;
                        if (CanSee(target)) { lastSeen = target.transform.position; lastSeenTime = Time.time; }
                    }
                    if (Time.time - lastSeenTime > loseAfter)
                    {
                        // Gözden kaybetti: son gördüğü yere gidip etrafa bakar
                        goal = lastSeen; target = null; Lunging.Value = false;
                        state = State.Search; stateTime = 0f; searchArrived = -1f;
                        break;
                    }
                    if (Time.time > nextGrowl) { nextGrowl = Time.time + 3f; SoundRpc("growl", 0.9f); }
                    var chaseTo = Time.time - lastSeenTime < 0.3f ? target.transform.position : lastSeen;
                    MoveTowards(chaseTo, chaseSpeed, 0.2f);
                    // Sadece az önce gördüğünü kapar: çalıda saklanana körlemesine çarpıp yakalamaz
                    if (Time.time - lastSeenTime < 0.5f && Vector3.Distance(Flat(target.transform.position), Flat(transform.position)) <= grabRange) Grab(target);
                    break;

                case State.Carry:
                    if (target == null || target.Hold.Value != Restraint.Carried) { EndCarry(); PickRoam(); break; }
                    var den = Den.Nearest(transform.position);
                    if (den == null) { Drop(); break; }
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

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Sunucu: kamyonun motoru gürledi — en yakın oyuncuya doğru koşar (sırtında biri yoksa).</summary>
        public void ServerAlert(Vector3 noisePos)
        {
            if (!IsServer || state == State.Carry || state == State.Stunned || state == State.Chase) return;
            PlayerStats best = null; float bd = float.MaxValue;
            foreach (var p in PlayerStats.All)
            {
                if (!Grabbable(p)) continue;
                float d = Vector3.Distance(p.transform.position, noisePos);
                if (d < bd) { bd = d; best = p; }
            }
            if (best == null) return;
            target = best;
            lastSeen = best.transform.position; lastSeenTime = Time.time;
            state = State.Chase; stateTime = 0f;
            Lunging.Value = true;
            SoundRpc("growl", 1f);
        }

        void Spot(PlayerStats p)
        {
            target = p;
            lastSeen = p.transform.position; lastSeenTime = Time.time;
            state = State.Spotted; stateTime = 0f;
            SoundRpc("growl", 1f);
            BurstRpc(FxManager.Burst.RingAir, transform.position + Vector3.up * 2f, 1);
            p.ToastFromServer("Tepegöz seni gördü! Koş, gözünden kaybol, çalıya girip eğil!");
        }

        void Grab(PlayerStats p)
        {
            if (!Grabbable(p)) { PickRoam(); return; }
            p.ServerCarry(this);
            CarryingClient.Value = p.OwnerClientId;
            Hits.Value = 0;
            struggle = 0f;
            escapeMeter = 0f;
            Lunging.Value = false;
            state = State.Carry;
            stateTime = 0f;
            AnnounceRpc($"Tepegöz {p.DisplayName} oyuncusunu kaptı! Peşine düşün: vurun ya da fenerle GÖZÜNE tutun!");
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
            Lunging.Value = false;
            state = State.Stunned;
            stateTime = 0f;
            SoundRpc("shriek", 1f);
        }

        /// <summary>Sunucu: sırttaki oyuncu çırpındı. strength = oyuncunun dayanıklılık oranı.</summary>
        public void ServerStruggle(float strength)
        {
            if (state != State.Carry) return;
            struggle = Mathf.Min(10f, struggle + strength);
            escapeMeter += strength;
            // Takımla oynarken çırpınmak sadece yavaşlatır; kurtarmak arkadaşların işi. Tek başınaysa kurtulabilir.
            if (PlayerStats.All.Count <= 1 && escapeMeter >= escapeAt && target != null)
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
            else if (attacker != null && attacker.IsAlive)
            {
                // Taşımıyorken vurmak onu sersemletmez: sadece sinirlenir ve vurana saldırır
                target = attacker;
                lastSeen = attacker.transform.position; lastSeenTime = Time.time;
                if (state != State.Chase)
                {
                    state = State.Chase; stateTime = 0f; Lunging.Value = true;
                    SoundRpc("growl", 1f);
                }
            }
        }

        [Rpc(SendTo.Everyone)]
        void HitFxRpc()
        {
            FxManager.Emit(FxManager.Burst.Dust, transform.position + Vector3.up * 1.4f, 6);
            FxManager.Emit(FxManager.Burst.Blood, transform.position + Vector3.up * 1.5f, 16);
            FxManager.Emit(FxManager.Burst.Leaves, transform.position + Vector3.up * 1.8f, 8);
            GameAudio.Play("chop", transform.position + Vector3.up * 1.4f, 1f);
            if (visual != null) FxManager.Shake(visual, 8f, 0.25f);
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message) => GameHUD.Toast(message);
    }
}
