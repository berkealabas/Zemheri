using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Bozuk kamyon: ormana dağılmış parçalar (akü, benzin bidonu...) yanına getirilip bırakılınca takılır.
    /// Bütün parçalar takılınca herkes kamyonun yanına toplanır ve kaçar.
    /// </summary>
    public class Truck : NetworkBehaviour
    {
        public static Truck Instance { get; private set; }

        [Tooltip("Gereken parçaların adları; Log.partName ile eşleşir.")]
        public string[] requiredParts = { "Akü", "Benzin" };
        [Tooltip("Her parça takılınca görünür olacak görseller (requiredParts ile aynı sırada).")]
        public GameObject[] partVisuals;
        public float installRadius = 4f;

        /// <summary>Takılan parçaların bit maskesi.</summary>
        public NetworkVariable<int> Installed = new(0);

        public int InstalledCount
        {
            get { int c = 0; for (int i = 0; i < requiredParts.Length; i++) if ((Installed.Value & (1 << i)) != 0) c++; return c; }
        }
        public bool Complete => InstalledCount >= requiredParts.Length;

        void Awake() => Instance = this;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Installed.OnValueChanged += (_, __) => RefreshVisuals();
            RefreshVisuals();
        }

        void RefreshVisuals()
        {
            if (partVisuals == null) return;
            for (int i = 0; i < partVisuals.Length; i++)
                if (partVisuals[i] != null) partVisuals[i].SetActive((Installed.Value & (1 << i)) != 0);
        }

        float nextExhaust;
        void Update()
        {
            // Hazır kamyon: egzozdan duman tüter, motor çalışıyor hissi
            if (!IsSpawned || !Complete || Time.time < nextExhaust) return;
            nextExhaust = Time.time + 0.25f;
            var rear = transform.position + transform.forward * 2.4f + transform.right * 0.6f + Vector3.up * 0.5f; // modelin önü -Z, arkası +Z
            FxManager.EmitAt(FxManager.Burst.Smoke, rear);
        }

        public bool InRange(Vector3 pos)
        {
            var a = pos - transform.position; a.y = 0f;
            return a.magnitude <= installRadius;
        }

        /// <summary>Sunucu: parçayı takar. Zaten takılıysa ya da gerekmiyorsa false.</summary>
        public bool ServerInstall(string part)
        {
            if (!IsServer) return false;
            int idx = System.Array.IndexOf(requiredParts, part);
            if (idx < 0 || (Installed.Value & (1 << idx)) != 0) return false;
            Installed.Value |= 1 << idx;
            InstallFxRpc(part, InstalledCount, requiredParts.Length);
            return true;
        }

        public void ServerReset() { if (IsServer) Installed.Value = 0; }

        [Rpc(SendTo.Everyone)]
        void InstallFxRpc(string part, int done, int total)
        {
            GameAudio.Play("build", transform.position, 1f);
            GameAudio.Play("pickup", transform.position, 1f);
            FxManager.Emit(FxManager.Burst.Sparks, transform.position + Vector3.up * 1.5f, 30);
            FxManager.Emit(FxManager.Burst.Smoke, transform.position + Vector3.up * 1.5f, 5);
            FxManager.Float(transform.position + Vector3.up * 3f, $"{part} takıldı! ({done}/{total})", new Color(0.6f, 1f, 0.6f));
            GameHUD.Toast(done >= total ? "Kamyon çalışıyor! Motor ısınana kadar dayanın!" : $"{part} takıldı. {total - done} parça kaldı.");
        }

        /// <summary>Isınan motorun gürültüsü: duman, gürleme, yakındakilere sarsıntı.</summary>
        [Rpc(SendTo.Everyone)]
        public void EngineFxRpc()
        {
            var rear = transform.position + transform.forward * 2.4f + Vector3.up * 0.6f;
            FxManager.Emit(FxManager.Burst.Smoke, rear, 10);
            GameAudio.Play("grind", transform.position, 1f, 0.05f);
            GameAudio.Play("thud", transform.position, 0.8f, 0.1f);
            var cam = Camera.main;
            if (cam != null && Vector3.Distance(cam.transform.position, transform.position) < 15f)
                foreach (var pc in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                    if (pc.IsOwner) pc.AddShake(0.12f);
        }
    }
}
