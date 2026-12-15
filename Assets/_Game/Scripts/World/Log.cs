using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    public enum LogSize : byte { Small, Big }

    /// <summary>
    /// Devrilen ağaçtan çıkan fizikli kütük. Kucaklanır, taşınır, atılır.
    /// Taşıyan oyuncu kütüğün sahibi (owner) olur ve fiziği kendi ekranında yürütür,
    /// böylece taşıma gecikmesiz hissettirir. Büyük kütük tek kişiye ağırdır; yardım eden hızlandırır.
    /// Kamp yanındaki odun yığınına bırakılınca depoya odun olarak eklenir.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Log : NetworkBehaviour
    {
        public const ulong NoCarrier = ulong.MaxValue;
        public static readonly List<Log> All = new();

        public LogSize size = LogSize.Small;
        public int woodValue = 2;
        public float holdDistance = 2f;
        public float throwSpeed = 11f;
        public float helperRange = 4.5f;
        [Tooltip("Boş değilse bu bir araç parçasıdır (ör. Akü). Kamyonun yanına bırakılınca takılır.")]
        public string partName = "";
        public bool IsPart => !string.IsNullOrEmpty(partName);

        /// <summary>Bu bir ölen oyuncunun ruhuysa onun ClientId'si.</summary>
        public NetworkVariable<ulong> SoulOf = new(ulong.MaxValue);
        public bool IsSoul => SoulOf.Value != ulong.MaxValue;

        public NetworkVariable<ulong> Carrier = new(NoCarrier);
        public NetworkVariable<int> Helpers = new(0);

        public bool IsCarried => Carrier.Value != NoCarrier;
        public bool IsBig => size == LogSize.Big;

        Rigidbody rb;
        float stuckTime;
        readonly HashSet<ulong> helpers = new();
        readonly Dictionary<ulong, float> farSince = new();
        Collider[] myColliders;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.useGravity = false;
            myColliders = GetComponentsInChildren<Collider>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            Carrier.OnValueChanged += OnCarrierChanged;
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            Carrier.OnValueChanged -= OnCarrierChanged;
            SetIgnorePlayers(false);
        }

        void OnCarrierChanged(ulong _, ulong now)
        {
            // Taşınırken hiçbir oyuncuya takılmasın (taşıyan da yardım eden de içinden geçebilir)
            SetIgnorePlayers(now != NoCarrier);
            if (now != NoCarrier) GameAudio.Play("rustle", transform.position, 0.5f);
        }

        readonly List<CharacterController> ignored = new();

        void SetIgnorePlayers(bool ignore)
        {
            foreach (var cc in ignored)
                if (cc != null) foreach (var c in myColliders) if (c != null) Physics.IgnoreCollision(c, cc, false);
            ignored.Clear();
            if (!ignore) return;
            foreach (var p in PlayerStats.All)
            {
                var cc = p != null ? p.GetComponent<CharacterController>() : null;
                if (cc == null) continue;
                foreach (var c in myColliders) if (c != null) Physics.IgnoreCollision(c, cc, true);
                ignored.Add(cc);
            }
        }

        /// <summary>Bu kütüğü yerel oyuncu mu taşıyor?</summary>
        public bool CarriedByLocal => NetworkManager != null && Carrier.Value == NetworkManager.LocalClientId;

        /// <summary>Yerel oyuncunun taşıdığı kütük (yoksa null).</summary>
        public static Log CarriedBy(ulong clientId)
        {
            foreach (var l in All) if (l != null && l.Carrier.Value == clientId) return l;
            return null;
        }

        float nextWisp;
        void LateUpdate()
        {
            // Ruh: parlayan iz bırakır ve hafifçe nabız gibi atar
            if (!IsSpawned || !IsSoul || Time.time < nextWisp) return;
            nextWisp = Time.time + 0.07f;
            FxManager.Emit(FxManager.Burst.Wisp, transform.position, 1);
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || rb.isKinematic) return;

            float g = 1f;
            var rule = GameManager.Instance != null ? GameManager.Instance.CurrentRule : null;
            if (rule != null) g = rule.gravityMultiplier;

            if (CarriedByLocal)
            {
                var player = NetworkManager.LocalClient?.PlayerObject;
                var ctrl = player != null ? player.GetComponent<PlayerController>() : null;
                if (ctrl == null || ctrl.Cam == null) return;
                var cam = ctrl.Cam.transform;

                var flatFwd = cam.forward; flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude < 0.01f) flatFwd = player.transform.forward;
                flatFwd.Normalize();

                var target = cam.position + cam.forward * holdDistance + Vector3.down * (IsBig ? 0.55f : 0.3f);
                var delta = target - rb.position;
                // Uzun süre yetişemiyorsa bir yere takılmıştır: bırak (hızlı dönüşlerde hemen düşmesin)
                if (delta.magnitude > 4f) { stuckTime += Time.fixedDeltaTime; if (stuckTime > 0.75f) { stuckTime = 0f; Drop(Vector3.zero); return; } }
                else stuckTime = 0f;

                rb.linearVelocity = Vector3.ClampMagnitude(delta * (IsBig ? 9f : 14f), IsBig ? 12f : 16f);
                rb.angularVelocity *= 0.6f;
                var desired = Quaternion.LookRotation(flatFwd) * Quaternion.Euler(0f, 0f, 0f);
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, desired, 0.2f));
            }
            else
            {
                rb.AddForce(Physics.gravity * g, ForceMode.Acceleration);
            }
        }

        // ---------------- Yerel (taşıyan) ----------------

        /// <summary>Taşıyan oyuncu: kütüğü bırakır ya da fırlatır.</summary>
        public void Drop(Vector3 throwDir)
        {
            if (!CarriedByLocal) return;
            if (throwDir != Vector3.zero && IsOwner && !rb.isKinematic)
            {
                // Ağır eşya zayıf fırlar: 70 kg akü ~3 m/s, 12 kg bidon ~11 m/s
                float k = Mathf.Clamp(18f / Mathf.Max(1f, rb.mass), 0.12f, 1f);
                if (IsPart || IsSoul) k = Mathf.Min(k, 0.3f); // akü/benzin/ruh: sadece biraz ileri bırakılır, uzağa fırlatılamaz
                rb.linearVelocity = throwDir.normalized * throwSpeed * k + Vector3.up * (0.6f + 1.6f * k);
                rb.angularVelocity = Random.insideUnitSphere * 2f;
                GameAudio.Play("rustle", transform.position, 0.8f);
            }
            ReleaseRpc();
        }

        // ---------------- Sunucu ----------------

        [Rpc(SendTo.Server)]
        public void GrabRpc(RpcParams p = default)
        {
            ulong sender = p.Receive.SenderClientId;
            if (Log.CarriedBy(sender) != null) return; // zaten bir şey taşıyor

            if (IsCarried)
            {
                // Büyük kütüğe yardım
                if (IsBig && Carrier.Value != sender && helpers.Add(sender)) Helpers.Value = helpers.Count;
                return;
            }
            Carrier.Value = sender;
            if (NetworkObject.OwnerClientId != sender) NetworkObject.ChangeOwnership(sender);
        }

        [Rpc(SendTo.Server)]
        public void ReleaseRpc(RpcParams p = default)
        {
            ulong sender = p.Receive.SenderClientId;
            if (Carrier.Value == sender)
            {
                Carrier.Value = NoCarrier;
                helpers.Clear();
                Helpers.Value = 0;
            }
            else if (helpers.Remove(sender)) Helpers.Value = helpers.Count;
        }

        public bool IsHelping(ulong clientId) => helpers.Contains(clientId);

        void Update()
        {
            if (!IsServer || !IsCarried) return;
            var nm = NetworkManager;
            var carrierObj = nm.SpawnManager.GetPlayerNetworkObject(Carrier.Value);
            var carrierStats = carrierObj != null ? carrierObj.GetComponent<PlayerStats>() : null;
            if (carrierStats == null || !carrierStats.IsAlive)
            {
                Carrier.Value = NoCarrier;
                helpers.Clear();
                Helpers.Value = 0;
                return;
            }
            // Bir saniyeden uzun süre uzak kalan ya da yere düşen yardımcılar bırakmış sayılır
            int before = helpers.Count;
            helpers.RemoveWhere(id =>
            {
                var o = nm.SpawnManager.GetPlayerNetworkObject(id);
                var s = o != null ? o.GetComponent<PlayerStats>() : null;
                if (s == null || !s.IsAlive) return true;
                if (Vector3.Distance(o.transform.position, transform.position) <= helperRange) { farSince.Remove(id); return false; }
                if (!farSince.TryGetValue(id, out var since)) { farSince[id] = Time.time; return false; }
                if (Time.time - since < 1f) return false;
                farSince.Remove(id);
                return true;
            });
            if (helpers.Count != before) Helpers.Value = helpers.Count;
        }
    }
}
