using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Can, susuzluk, yere düşme/ölme ve rol. Değerleri sadece sunucu yazar.
    /// Çevre tehlikeleri (asit yağmuru, karanlık, susuzluk) burada uygulanır.
    /// </summary>
    public class PlayerStats : NetworkBehaviour
    {
        public static readonly List<PlayerStats> All = new();

        public const float MaxHealth = 100f;
        public const float MaxThirst = 100f;
        public const float DownedDuration = 60f;
        /// <summary>İpte asılıyken / çukurdayken Hortlak'ın gelip öldürmesine kalan süre.</summary>
        public static float HangKillTime => 16f * (GameManager.Instance != null ? GameManager.Instance.TimeMul : 1f);
        public static float PitKillTime => 20f * (GameManager.Instance != null ? GameManager.Instance.TimeMul : 1f);

        [Tooltip("Susuzluk çubuğunun normalde kaç saniyede biteceği.")]
        public float thirstSeconds = 300f;
        public float thirstDamagePerSecond = 1f;

        public NetworkVariable<float> Health = new(MaxHealth);
        public NetworkVariable<float> Thirst = new(MaxThirst);
        public NetworkVariable<PlayerState> State = new(PlayerState.Alive);
        public NetworkVariable<float> DownedTimeLeft = new(0f);
        public NetworkVariable<bool> Sheltered = new(false);
        public NetworkVariable<bool> InDarkness = new(false);

        // ---- Tutulma: kapan, canavar sırtı, koza ----
        /// <summary>Demir çivi taşıyor mu (Albastı ona bir kez dokunamaz).</summary>
        public NetworkVariable<bool> HasIron = new(false);
        /// <summary>Albastı yalnızlık korkusu 0..1 (ekran kızarır).</summary>
        public NetworkVariable<float> Dread = new(0f);
        public NetworkVariable<Restraint> Hold = new(Restraint.None);
        /// <summary>Taşıyan canavarın NetworkObjectId'si (Carried iken).</summary>
        public NetworkVariable<ulong> HoldObject = new(0);
        /// <summary>Kozada kalan süre.</summary>
        public NetworkVariable<float> HoldTimeLeft = new(0f);
        /// <summary>Kurtarma ilerlemesi 0..1.</summary>
        public NetworkVariable<float> ReleaseProgress = new(0f);
        public NetworkVariable<int> Rescuers = new(0);

        public const float CocoonSeconds = 75f;
        BearTrap heldTrap;
        public BearTrap HeldTrap => heldTrap;
        /// <summary>Sunucu: tutulmanın başladığı an (Taşıyıcı biraz bekleyip gelsin).</summary>
        [System.NonSerialized] public float HoldSince;
        /// <summary>Sunucu: canavardan kurtulan oyuncu bir süre tekrar kapılmaz.</summary>
        [System.NonSerialized] public float GrabImmuneUntil;
        [System.NonSerialized] public float DownedSince;
        float screamTimer;
        readonly Dictionary<ulong, float> rescuerTick = new();

        public NetworkVariable<Unity.Collections.FixedString32Bytes> PlayerName = new(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public string DisplayName => PlayerName.Value.Length > 0 ? PlayerName.Value.ToString() : $"Oyuncu {OwnerClientId + 1}";
        public bool IsAlive => State.Value == PlayerState.Alive;

        float darkTimer;
        PlayerController controller;
        PlayerInteraction interaction;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            interaction = GetComponent<PlayerInteraction>();
        }

        GameObject cocoonVisual;

        void OnHoldChanged(Restraint _, Restraint now)
        {
            if (now == Restraint.Cocooned && cocoonVisual == null)
            {
                cocoonVisual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(cocoonVisual.GetComponent<Collider>());
                cocoonVisual.name = "Cocoon";
                cocoonVisual.transform.SetParent(transform, false);
                cocoonVisual.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                cocoonVisual.transform.localScale = new Vector3(1.25f, 2.3f, 1.25f);
                var mat = FxManager.FromTemplate("Lit", "Universal Render Pipeline/Lit");
                mat.SetColor("_BaseColor", new Color(0.82f, 0.86f, 0.74f));
                mat.SetFloat("_Smoothness", 0.6f);
                cocoonVisual.GetComponent<Renderer>().sharedMaterial = mat;
            }
            else if (now != Restraint.Cocooned && cocoonVisual != null)
            {
                Destroy(cocoonVisual);
                cocoonVisual = null;
            }
        }

        Renderer[] bodyRenderers;

        void OnStateChanged(PlayerState _, PlayerState now)
        {
            // Ölen oyuncu görünmez olur (yerinde ruhu kalır); dirilince geri gelir
            if (bodyRenderers == null)
                bodyRenderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r.GetComponentInParent<Camera>() == null);
            foreach (var r in bodyRenderers) if (r != null) r.enabled = now != PlayerState.Dead;
        }

        public override void OnNetworkSpawn()
        {
            State.OnValueChanged += OnStateChanged;
            Hold.OnValueChanged += OnHoldChanged;
            All.Add(this);
            if (GetComponent<PlayerFootsteps>() == null) gameObject.AddComponent<PlayerFootsteps>();
            if (IsOwner) { GameSettings.Load(); PlayerName.Value = GameSettings.CleanName(GameSettings.PlayerName); }
            if (GetComponent<PlayerFlashlight>() == null) gameObject.AddComponent<PlayerFlashlight>();
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        void Update()
        {
            if (!IsServer) return;
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying) return;

            float dt = Time.deltaTime;

            if (Hold.Value != Restraint.None)
            {
                TickHold(dt);
                if (Hold.Value == Restraint.Carried || Hold.Value == Restraint.Cocooned) return; // yere düşme süresi durur
            }

            if (State.Value == PlayerState.Downed)
            {
                DownedTimeLeft.Value -= dt;
                if (DownedTimeLeft.Value <= 0f)
                {
                    if (Hold.Value == Restraint.Trapped) { Hold.Value = Restraint.None; heldTrap = null; }
                    State.Value = PlayerState.Dead;
                    gm.ReportDied();
                    gm.ServerOnPlayerDied(this);
                }
                return;
            }
            if (State.Value == PlayerState.Dead) return;

            var rule = gm.CurrentRule;

            // Susuzluk
            float mult = rule != null ? rule.thirstMultiplier : 1f;
            Thirst.Value = Mathf.Max(0f, Thirst.Value - MaxThirst / thirstSeconds * mult * dt);
            if (Thirst.Value <= 0f) Damage(thirstDamagePerSecond * dt);

            // Asit yağmuru: gece, çatı altında değilse
            bool sheltered = IsUnderRoof();
            Sheltered.Value = sheltered;
            if (rule != null && rule.nightAcidRain && gm.IsNight && !sheltered)
                Damage(rule.acidDamagePerSecond * dt);

            // Karanlık: gece, ışık alanı dışında
            bool dark = gm.IsNight && !LightSource.IsLit(transform.position);
            InDarkness.Value = dark;
            if (rule != null && rule.darknessHurts && dark)
            {
                darkTimer += dt;
                if (darkTimer > rule.darknessGrace) Damage(rule.darknessDamagePerSecond * dt);
            }
            else darkTimer = 0f;
        }

        // ---------- Tutulma (sunucu) ----------

        void TickHold(float dt)
        {
            switch (Hold.Value)
            {
                case Restraint.Trapped:
                    if (IsAlive) Damage(2f * dt);
                    screamTimer -= dt;
                    // Çığlık sadece arkadaşlar için bir ipucu: canavarlar duymaz, yerdeyken de susar
                    if (screamTimer <= 0f && IsAlive) { screamTimer = 4f; ScreamRpc(); }
                    break;
                case Restraint.Hanging:
                    screamTimer -= dt;
                    if (screamTimer <= 0f && IsAlive) { screamTimer = 5f; ScreamRpc(); }
                    HoldTimeLeft.Value -= dt;
                    if (HoldTimeLeft.Value <= 0f) { ServerKillHeld("Hortlak seni ipte yakaladı..."); return; }
                    break;
                case Restraint.InPit:
                    screamTimer -= dt;
                    if (screamTimer <= 0f && IsAlive) { screamTimer = 6f; ScreamRpc(); }
                    HoldTimeLeft.Value -= dt;
                    if (HoldTimeLeft.Value <= 0f) { ServerKillHeld("Hortlak çukura indi..."); return; }
                    break;
                case Restraint.Cocooned:
                    HoldTimeLeft.Value -= dt;
                    if (HoldTimeLeft.Value <= 0f)
                    {
                        Hold.Value = Restraint.None;
                        State.Value = PlayerState.Dead;
                        GameManager.Instance?.ReportDied();
                        GameManager.Instance?.ServerOnPlayerDied(this);
                        return;
                    }
                    break;
            }

            // Kurtarma: son 0.35 sn içinde E'ye basan kurtarıcılar
            int n = 0; bool self = false;
            foreach (var kv in rescuerTick)
                if (Time.time - kv.Value < 0.35f) { if (kv.Key == OwnerClientId) self = true; else n++; }
            if (Rescuers.Value != n) Rescuers.Value = n;

            float rate = 0f;
            if (Hold.Value == Restraint.Trapped) rate = n >= 2 ? 1f / 1.5f : n == 1 ? 1f / 3.5f : 0f;
            else if (Hold.Value == Restraint.Cocooned) rate = n >= 1 ? 1f / (n >= 2 ? 1.5f : 3f) : 0f;
            else if (Hold.Value == Restraint.Hanging) rate = n >= 1 ? 1f / 1.5f : 0f;
            else if (Hold.Value == Restraint.InPit) rate = n >= 1 ? 1f / (n >= 2 ? 1f : 2f) : 0f;

            if (rate > 0f)
            {
                ReleaseProgress.Value = Mathf.Min(1f, ReleaseProgress.Value + rate * dt);
                if (ReleaseProgress.Value >= 1f) ServerFree();
            }
            // (koza artık 3 isabetli mini oyunla açılıyor; ilerleme geri gitmez)
        }

        /// <summary>Sunucu: bir oyuncu (ya da kendisi) kurtarma tuşuna basılı tutuyor.</summary>
        public void ServerRescueTick(ulong helper)
        {
            if (!IsServer || Hold.Value == Restraint.None || Hold.Value == Restraint.Carried) return;
            rescuerTick[helper] = Time.time;
            if (helper != OwnerClientId) lastRescuer = helper;
        }

        ulong lastRescuer = ulong.MaxValue;

        /// <summary>Sunucu: bir arkadaş kurtarma mini oyununu tutturdu. Tek isabet yeter.</summary>
        float nextHelperHit;
        public bool ServerHelperRescue(ulong helper)
        {
            if (!IsServer || helper == OwnerClientId) return false;
            if (State.Value == PlayerState.Downed && Hold.Value == Restraint.None) return Revive();
            if (Hold.Value == Restraint.None || Hold.Value == Restraint.Carried) return false;
            if (Hold.Value == Restraint.Cocooned)
            {
                // Koza: 3 isabet gerekir
                if (Time.time < nextHelperHit) return false;
                nextHelperHit = Time.time + 0.2f;
                ReleaseProgress.Value = Mathf.Min(1f, ReleaseProgress.Value + 0.34f);
                if (ReleaseProgress.Value < 1f) return false;
            }
            rescuerTick[helper] = Time.time;
            lastRescuer = helper;
            ServerFree();
            return true;
        }

        public void ServerHang(BearTrap trap)
        {
            if (!IsServer) return;
            heldTrap = trap;
            Hold.Value = Restraint.Hanging;
            HoldSince = Time.time;
            HoldTimeLeft.Value = HangKillTime;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            screamTimer = 0.3f;
            GameManager.Instance?.ReportStat("trap");
            TeleportOwnerRpc(trap.HangPoint - Vector3.up * 1.0f);
            ToastFromServer("İP TUZAĞI! Baş aşağı asıldın. Mini oyunla ipi kes ya da arkadaşın indirsin — Hortlak geliyor!");
            GameManager.Instance?.ServerSpawnScavenger(this, HangKillTime);
        }

        public void ServerPit(BearTrap trap)
        {
            if (!IsServer) return;
            heldTrap = trap;
            Hold.Value = Restraint.InPit;
            HoldSince = Time.time;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            GameManager.Instance?.ReportStat("trap");
            TeleportOwnerRpc(trap.PitBottom + Vector3.up * 0.05f);
            ToastFromServer("ÇUKURA DÜŞTÜN! Mini oyunla tırman ya da arkadaşın çeksin — Hortlak geliyor!");
            HoldTimeLeft.Value = PitKillTime;
            GameManager.Instance?.ServerSpawnScavenger(this, PitKillTime);
        }

        /// <summary>Sahip: çukurda tırmanma hamlesi. strength = dayanıklılık oranı (0..1).</summary>
        [Rpc(SendTo.Server)]
        public void ClimbRpc(float strength)
        {
            if (Hold.Value != Restraint.InPit || !IsAlive || Time.time < nextSkill) return;
            nextSkill = Time.time + 0.12f;
            ReleaseProgress.Value = Mathf.Min(1f, ReleaseProgress.Value + 0.09f * Mathf.Clamp01(strength));
            if (ReleaseProgress.Value >= 1f) ServerFree();
        }

        public void ServerTrap(BearTrap trap)
        {
            if (!IsServer) return;
            heldTrap = trap;
            HoldSince = Time.time;
            GameManager.Instance?.ReportStat("trap");
            Hold.Value = Restraint.Trapped;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            screamTimer = 0.2f;
            ToastFromServer("KAPANA YAKALANDIN! Mini oyunla kurtul ya da arkadaşların açsın.");
        }

        public void ServerCarry(Carrier carrier)
        {
            if (!IsServer) return;
            if (heldTrap != null) heldTrap = null; // kapan bacağı bıraktı, canavar kopardı
            GameManager.Instance?.ReportStat("carried");
            Hold.Value = Restraint.Carried;
            HoldObject.Value = carrier.NetworkObjectId;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            ToastFromServer("Tepegöz seni kaptı! Çırpın (Space / sol tık) ve onu yavaşlat, arkadaşların ona vurup seni kurtarmalı!");
        }

        public void ServerDropFromCarrier(Vector3 at)
        {
            if (!IsServer) return;
            Hold.Value = Restraint.None;
            HoldObject.Value = 0;
            GrabImmuneUntil = Time.time + 10f;
            at.y = GroundAt(at) + 0.1f;
            TeleportOwnerRpc(at);
        }

        public void ServerCocoon(Den den)
        {
            if (!IsServer) return;
            Hold.Value = Restraint.Cocooned;
            HoldObject.Value = 0;
            GameManager.Instance?.ReportStat("cocoon");
            HoldTimeLeft.Value = CocoonSeconds;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            TeleportOwnerRpc(den.NextSlot() + Vector3.up * 0.1f);
        }

        /// <summary>Sunucu: ölen oyuncuyu verilen yerde diriltir.</summary>
        public void ServerRespawn(Vector3 at, float health)
        {
            if (!IsServer) return;
            Hold.Value = Restraint.None;
            HoldObject.Value = 0;
            ReleaseProgress.Value = 0f;
            heldTrap = null;
            State.Value = PlayerState.Alive;
            Health.Value = health;
            DownedTimeLeft.Value = 0f;
            TeleportOwnerRpc(at);
        }

        /// <summary>Sunucu: ipte/çukurda süresi biten oyuncu ölür (kurtarılmadı).</summary>
        void ServerKillHeld(string msg)
        {
            ServerFree(silent: true);
            State.Value = PlayerState.Dead;
            Health.Value = 0f;
            GameManager.Instance?.ReportDied();
            GameManager.Instance?.ServerOnPlayerDied(this, lastReleasePos);
            ToastFromServer(msg);
        }

        /// <summary>Sunucu: Hortlak'a vuruldu, kurbanın süresi uzar.</summary>
        public void ServerAddHoldTime(float seconds, float max)
        {
            if (!IsServer) return;
            if (Hold.Value != Restraint.Hanging && Hold.Value != Restraint.InPit) return;
            HoldTimeLeft.Value = Mathf.Min(max, HoldTimeLeft.Value + seconds);
        }

        Vector3 lastReleasePos;

        void ServerFree(bool silent = false)
        {
            var was = Hold.Value;
            lastReleasePos = transform.position;
            if (!silent && lastRescuer != ulong.MaxValue && rescuerTick.TryGetValue(lastRescuer, out var tk) && Time.time - tk < 0.5f)
                GameManager.Instance?.ReportStat("rescue");
            lastRescuer = ulong.MaxValue;
            // Asılıyken ya da çukurdayken: yere / çukurun kenarına bırak
            if (heldTrap != null && was == Restraint.Hanging)
            {
                lastReleasePos = heldTrap.transform.position + Vector3.up * 0.15f;
                TeleportOwnerRpc(lastReleasePos);
            }
            else if (heldTrap != null && was == Restraint.InPit)
            {
                // Çukurun kenarına, deliğin dışına bırak
                var dir = Random.insideUnitCircle.normalized;
                var edge = heldTrap.transform.position + new Vector3(dir.x, 0f, dir.y) * (heldTrap.pitRadius + 1.4f);
                edge.y = GroundAt(edge) + 0.3f;
                lastReleasePos = edge;
                TeleportOwnerRpc(edge);
            }
            GrabImmuneUntil = Time.time + 6f;
            Hold.Value = Restraint.None;
            HoldObject.Value = 0;
            ReleaseProgress.Value = 0f;
            rescuerTick.Clear();
            heldTrap = null;
            if (was == Restraint.Cocooned && State.Value == PlayerState.Downed) Revive();
            if (silent) return;
            FreedRpc(was switch
            {
                Restraint.Trapped => "Kapan açıldı!",
                Restraint.Hanging => "İp kesildi!",
                Restraint.InPit => "Çukurdan çıktın!",
                _ => "Kozadan kurtuldun!"
            });
        }

        static float GroundAt(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : p.y;
        }

        [Rpc(SendTo.Everyone)]
        void ScreamRpc()
        {
            GameAudio.Play("scream", transform.position + Vector3.up * 1.5f, 0.8f, 0.15f);
        }

        [Rpc(SendTo.Everyone)]
        void FreedRpc(string msg)
        {
            GameAudio.Play("snap", transform.position, 0.5f, 0.1f);
            FxManager.Emit(FxManager.Burst.Sparks, transform.position + Vector3.up * 0.3f, 10);
            FxManager.Emit(FxManager.Burst.Dust, transform.position + Vector3.up * 0.2f, 6);
            FxManager.EmitAt(FxManager.Burst.RingGround, transform.position + Vector3.up * 0.05f);
            FxManager.Float(transform.position + Vector3.up * 2f, msg, new Color(0.6f, 1f, 0.6f));
        }

        float nextSkill;

        /// <summary>Sahip: kapan mini oyununda E'ye bastı. Başarı ilerletir; ıska can ve gürültüye mal olur.</summary>
        [Rpc(SendTo.Server)]
        public void SkillCheckRpc(bool success)
        {
            var h = Hold.Value;
            if ((h != Restraint.Trapped && h != Restraint.Hanging && h != Restraint.InPit) || !IsAlive || Time.time < nextSkill) return;
            nextSkill = Time.time + 0.3f;
            if (success)
            {
                ReleaseProgress.Value = Mathf.Min(1f, ReleaseProgress.Value + 0.34f);
                if (ReleaseProgress.Value >= 1f) ServerFree();
            }
            else
            {
                // Iska: sadece biraz can gider (ilerleme geri gitmez)
                Damage(4f);
            }
        }

        /// <summary>Sahip: taşınırken çırpınma.</summary>
        [Rpc(SendTo.Server)]
        public void StruggleRpc(float strength)
        {
            if (Hold.Value != Restraint.Carried || !IsAlive) return;
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(HoldObject.Value, out var no))
                no.GetComponent<Carrier>()?.ServerStruggle(Mathf.Clamp01(strength));
        }

        bool IsUnderRoof()
        {
            var origin = transform.position + Vector3.up * 1.0f;
            var hits = Physics.RaycastAll(origin, Vector3.up, 20f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                var s = h.collider.GetComponentInParent<Structure>();
                if (s != null && s.type == StructureType.Roof && s.IsComplete) return true;
            }
            return false;
        }

        /// <summary>Sunucu: hasar uygular, can biterse oyuncu yere düşer.</summary>
        public void Damage(float amount)
        {
            if (!IsServer || State.Value != PlayerState.Alive || amount <= 0f) return;
            Health.Value = Mathf.Max(0f, Health.Value - amount);
            if (Health.Value <= 0f)
            {
                State.Value = PlayerState.Downed;
                DownedSince = Time.time;
                DownedTimeLeft.Value = DownedDuration;
                GameManager.Instance?.ReportDowned();
                GameManager.Instance?.AnnounceDowned(DisplayName);
            }
        }

        public void Heal(float amount)
        {
            if (!IsServer || State.Value != PlayerState.Alive) return;
            Health.Value = Mathf.Min(MaxHealth, Health.Value + amount);
        }

        public void Drink(float amount)
        {
            if (!IsServer) return;
            Thirst.Value = Mathf.Min(MaxThirst, Thirst.Value + amount);
        }

        /// <summary>Sunucu: yerdeki oyuncuyu ayağa kaldırır.</summary>
        public bool Revive()
        {
            if (!IsServer || State.Value != PlayerState.Downed) return false;
            State.Value = PlayerState.Alive;
            Health.Value = 35f;
            DownedTimeLeft.Value = 0f;
            GameManager.Instance?.ReportRevived();
            return true;
        }

        /// <summary>Sunucu: gün başında oyuncuyu tazeler ve kampa ışınlar.</summary>
        public void ServerResetForNewDay(Vector3 spawnPos)
        {
            if (!IsServer) return;
            State.Value = PlayerState.Alive;
            Hold.Value = Restraint.None;
            HoldObject.Value = 0;
            ReleaseProgress.Value = 0f;
            heldTrap = null;
            Health.Value = MaxHealth;
            Thirst.Value = MaxThirst;
            DownedTimeLeft.Value = 0f;
            darkTimer = 0f;
            TeleportOwnerRpc(spawnPos);
        }

        public void ToastFromServer(string message)
        {
            if (interaction != null) interaction.ToastOwner(message);
        }

        [Rpc(SendTo.Owner)]
        void TeleportOwnerRpc(Vector3 position)
        {
            if (controller != null) controller.Teleport(position);
            else transform.position = position;
        }
    }
}
