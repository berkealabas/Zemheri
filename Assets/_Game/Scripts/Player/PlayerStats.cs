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

        [Tooltip("Susuzluk çubuğunun normalde kaç saniyede biteceği.")]
        public float thirstSeconds = 300f;
        public float thirstDamagePerSecond = 1f;

        public NetworkVariable<float> Health = new(MaxHealth);
        public NetworkVariable<float> Thirst = new(MaxThirst);
        public NetworkVariable<PlayerState> State = new(PlayerState.Alive);
        public NetworkVariable<float> DownedTimeLeft = new(0f);
        public NetworkVariable<PlayerRole> Role = new(PlayerRole.Doktor);
        public NetworkVariable<bool> Sheltered = new(false);
        public NetworkVariable<bool> InDarkness = new(false);

        public string DisplayName => $"Oyuncu {OwnerClientId + 1}";
        public bool IsAlive => State.Value == PlayerState.Alive;

        float darkTimer;
        PlayerController controller;
        PlayerInteraction interaction;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            interaction = GetComponent<PlayerInteraction>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer)
            {
                // Rol, sunucuya katılma sırasına göre atanır.
                Role.Value = (PlayerRole)((All.Count - 1) % 4);
            }
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        void Update()
        {
            if (!IsServer) return;
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying) return;

            float dt = Time.deltaTime;

            if (State.Value == PlayerState.Downed)
            {
                DownedTimeLeft.Value -= dt;
                if (DownedTimeLeft.Value <= 0f)
                {
                    State.Value = PlayerState.Dead;
                    gm.ReportDied();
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
