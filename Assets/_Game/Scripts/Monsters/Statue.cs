using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// HEYKEL: taştan, uzun, yüzsüz bir figür. Biri ona BAKIYORSA kıpırdamaz.
    /// Kimse bakmadığı an en yakın oyuncuya hızla yürür; her kıpırdayışta pozu değişir (kollar biraz daha uzanmış).
    /// Hareket ederken taş sürtünmesi duyulur: arkanda bir gıcırtı duyarsan dön ve bak!
    /// Dokunduğu oyuncuyu yere düşürür. Takım halinde biri hep ona bakmalı; yandan bakma (Q/E) ve arkaya bakma (V) işe yarar.
    /// Vurmak işe yaramaz.
    /// </summary>
    public class Statue : Monster
    {
        public float moveSpeed = 6.5f;
        public float killRange = 1.25f;
        [Tooltip("Oyuncunun bakış yönünden yatayda bu açı içindeyse 'görülüyor' sayılır (ekran kenarını da kapsasın diye geniş)")]
        public float viewHalfAngleH = 58f;
        public float viewHalfAngleV = 42f;
        public float viewRange = 70f;
        [Tooltip("Birini düşürdükten sonra kıpırdamadan beklediği süre")] public float restAfterKill = 6f;
        [Tooltip("Pozlar (Visual altındaki çocuklar). Her kıpırdayışta biri seçilir.")] public GameObject[] poses;

        public NetworkVariable<byte> Pose = new(0);

        bool moving;
        float rest, unseenFor, nextGrind, nextCheck;
        bool observed = true;
        PlayerStats target;
        Vector3 stuckFrom; float stuckTime;

        public bool IsObserved => observed;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Pose.OnValueChanged += (_, v) => ShowPose(v);
            ShowPose(Pose.Value);
            if (IsServer) Pose.Value = (byte)Random.Range(0, Mathf.Max(1, poses != null ? poses.Length : 1));
        }

        void ShowPose(byte v)
        {
            if (poses == null) return;
            for (int i = 0; i < poses.Length; i++) if (poses[i] != null) poses[i].SetActive(i == v % poses.Length);
        }

        // Heykel sallanmaz, toz kaldırmaz: taban sınıfın yürüme animasyonu yok
        protected override void LateUpdate() { }

        /// <summary>Herhangi bir oyuncu (yerde olsa bile) heykeli görüş alanında ve arada engel olmadan görüyor mu?</summary>
        bool ComputeObserved()
        {
            var center = transform.position + Vector3.up * 1.1f;
            foreach (var p in PlayerStats.All)
            {
                if (p == null || p.State.Value == PlayerState.Dead || p.Hold.Value == Restraint.Cocooned) continue;
                var ctrl = p.GetComponent<PlayerController>();
                if (ctrl == null) continue;
                var eye = ctrl.EyePosition;
                var look = ctrl.LookDir.Value;
                if (look.sqrMagnitude < 0.5f) look = p.transform.forward;
                var to = center - eye;
                float dist = to.magnitude;
                if (dist > viewRange) continue;
                if (dist > 1.5f)
                {
                    // Bakış uzayında yatay/dikey açı
                    var rot = Quaternion.Inverse(Quaternion.LookRotation(look, Vector3.up));
                    var local = rot * to;
                    float h = Mathf.Abs(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg);
                    float v = Mathf.Abs(Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg);
                    if (local.z <= 0f || h > viewHalfAngleH || v > viewHalfAngleV) continue;
                }
                // Baş, göğüs ya da ayaklardan biri görünüyorsa yeter
                if (Visible(eye, transform.position + Vector3.up * 1.95f) ||
                    Visible(eye, transform.position + Vector3.up * 1.2f) ||
                    Visible(eye, transform.position + Vector3.up * 0.35f))
                    return true;
            }
            return false;
        }

        bool Visible(Vector3 eye, Vector3 point)
        {
            var to = point - eye;
            float dist = to.magnitude;
            if (dist < 0.01f) return true;
            foreach (var h in Physics.RaycastAll(eye, to / dist, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<Statue>() == this) continue;
                if (h.collider.GetComponentInParent<PlayerStats>() != null || h.collider.GetComponentInParent<Monster>() != null) continue;
                if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
                return false;
            }
            return !Concealment.Blocks(eye, point);
        }

        PlayerStats NearestPrey()
        {
            PlayerStats best = null; float bd = float.MaxValue;
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive) continue;
                if (p.Hold.Value == Restraint.Carried || p.Hold.Value == Restraint.Cocooned) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        void Update()
        {
            if (!IsServer) return;
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + 0.05f;
                observed = ComputeObserved();
            }
            if (rest > 0f) { rest -= Time.deltaTime; Stop(); return; }
            if (observed) { unseenFor = 0f; Stop(); return; }

            unseenFor += Time.deltaTime;
            if (unseenFor < 0.12f) return;

            if (target == null || !target.IsAlive || Time.frameCount % 30 == 0) target = NearestPrey();
            if (target == null) { Stop(); return; }

            if (!moving)
            {
                moving = true;
                // Her kıpırdayışta başka bir poz: bir dahaki bakışında "yer değiştirmiş" hissi
                int n = poses != null && poses.Length > 0 ? poses.Length : 1;
                if (n > 1) Pose.Value = (byte)((Pose.Value + Random.Range(1, n)) % n);
                stuckFrom = transform.position; stuckTime = 0f;
            }

            var tp = target.transform.position;
            MoveTowards(tp, moveSpeed, 0.3f);
            // Dönerken bile yüzü hep hedefe
            var flat = tp - transform.position; flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat);

            if (Time.time >= nextGrind) { nextGrind = Time.time + 0.42f; SoundRpc("grind", 0.9f); }

            // Takılma: 1.5 sn'de 1 m'den az ilerlediyse yana kaydır (oyun AI rehberindeki "stuck timeout")
            stuckTime += Time.deltaTime;
            if (stuckTime > 1.5f)
            {
                if (Vector3.Distance(stuckFrom, transform.position) < 1f)
                {
                    var side = Quaternion.Euler(0, Random.value < 0.5f ? 90f : -90f, 0) * flat.normalized * 1.5f;
                    var np = transform.position + side; np.y = GroundY(np);
                    transform.position = np;
                }
                stuckFrom = transform.position; stuckTime = 0f;
            }

            if (Vector3.Distance(Flat(tp), Flat(transform.position)) <= killRange) Kill(target);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void Stop()
        {
            if (moving) { moving = false; SetGait(0f); }
        }

        void Kill(PlayerStats p)
        {
            p.Damage(9999f);
            BurstRpc(FxManager.Burst.Blood, p.transform.position + Vector3.up * 1.2f, 22);
            BurstRpc(FxManager.Burst.Dust, transform.position + Vector3.up * 0.5f, 14);
            p.ToastFromServer("Heykel... arkanda duruyordu.");
            AnnounceRpc($"Heykel {p.DisplayName} oyuncusunu düşürdü! Ona bakmayı bırakmayın!");
            SoundRpc("snap", 0.8f);
            rest = restAfterKill;
            target = null;
            Stop();
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message) => GameHUD.Toast(message);

        public override void ServerHit(PlayerStats attacker)
        {
            // Taş: vurmanın faydası yok, sadece ses çıkar
            BurstRpc(FxManager.Burst.StoneSparks, transform.position + Vector3.up * 1.3f, 8);
            SoundRpc("stone", 1f);
            NoiseEvents.Emit(transform.position, 20f, attacker);
        }
    }
}
