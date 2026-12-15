using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Birinci şahıs hareket. Sadece sahibi (owner) yürütür; konum NetworkTransform ile paylaşılır.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : NetworkBehaviour
    {
        public float walkSpeed = 4f;
        public float sprintSpeed = 7f;
        public float lookSensitivity = 2f;
        public float gravity = -20f;
        public float jumpHeight = 1.1f;
        public float jumpStaminaCost = 8f;
        public float crouchSpeed = 2f;
        public float standHeight = 1.8f;
        public float crouchHeight = 1.1f;
        public float maxStamina = 100f;
        public float sprintCostPerSecond = 9f;
        public float staminaRegenPerSecond = 16f;

        [SerializeField] Camera playerCamera;
        [SerializeField] Renderer[] hideForOwner;

        /// <summary>Sahibin yazdığı gürültü seviyesi (0-1). Sunucu "Sessiz Orman" kuralı için okur.</summary>
        public NetworkVariable<float> Noise = new(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Herkese görünen çömelme (canavarların görüşü için).</summary>
        public NetworkVariable<bool> CrouchedNet = new(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Ayak sesi için yürüyüş: 0 durmuş/havada, 1 çömelerek, 2 yürüyerek, 3 koşarak.</summary>
        public NetworkVariable<byte> Gait = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>El feneri açık mı (herkes görür; Taşıyıcı ışığı uzaktan fark eder).</summary>
        public NetworkVariable<bool> FlashlightOn = new(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Kameranın baktığı yön (fenerin nereye tutulduğu: Tepegöz'ün gözü, Karakoncolos).</summary>
        public NetworkVariable<Vector3> LookDir = new(Vector3.forward,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        float nextLookSync;

        /// <summary>Gözün dünyadaki yaklaşık yeri (her makinede).</summary>
        public Vector3 EyePosition
        {
            get
            {
                if (IsOwner && playerCamera != null) return playerCamera.transform.position;
                var st = stats != null ? stats : GetComponent<PlayerStats>();
                bool down = st != null && st.State.Value == PlayerState.Downed;
                return transform.position + Vector3.up * (down ? 0.4f : IsCrouching ? 1.0f : 1.6f);
            }
        }

        public float Stamina { get; private set; }

        /// <summary>Çırpınma/tırmanma gibi hamlelerde dayanıklılık harcar. Yetmezse false.</summary>
        public bool SpendStamina(float amount)
        {
            if (Stamina < amount) return false;
            Stamina -= amount;
            return true;
        }
        /// <summary>0 = duruyor, 1 = koşuyor. Baltanın sallanması için.</summary>
        public float MoveSpeedNormalized { get; private set; }
        bool crouchLocal;
        /// <summary>Sadece testler için: çömelmeyi zorla.</summary>
        public static bool TestForceCrouch;
        public bool IsCrouching => IsOwner ? crouchLocal : CrouchedNet.Value;
        float landingDip;
        Vector3 knockback;
        bool wasGrounded = true;

        float shake;

        /// <summary>Kamerayı kısa süre sarsar (vuruş, devrilen ağaç).</summary>
        public void AddShake(float amount) => shake = Mathf.Min(0.6f, shake + amount);
        public Camera Cam => playerCamera;
        public bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;

        CharacterController cc;
        PlayerStats stats;
        float pitch;
        float verticalVelocity;
        float noiseSpikeUntil;
        float noiseSpikeLevel;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            stats = GetComponent<PlayerStats>();
            Stamina = maxStamina;
        }

        public override void OnNetworkSpawn()
        {
            bool mine = IsOwner;
            if (playerCamera != null)
            {
                playerCamera.enabled = mine;
                var listener = playerCamera.GetComponent<AudioListener>();
                if (listener != null) listener.enabled = mine;
            }
            if (mine)
            {
                foreach (var r in hideForOwner) if (r != null) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                // Sahnedeki menü kamerasını kapat
                var menuCam = GameObject.Find("MenuCamera");
                if (menuCam != null) menuCam.SetActive(false);
                LockCursor(true);
            }
            cc.enabled = mine;
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) LockCursor(false);
        }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            if (!IsOwner) return;

            if (GameInput.CancelDown()) LockCursor(false);

            // Güvenlik: zeminin altına düşen oyuncu kampa geri döner
            if (transform.position.y < -30f) Teleport(new Vector3(Random.Range(-3f, 3f), 2f, Random.Range(-3f, 3f)));
            UnderGroundSafety();

            bool alive = stats == null || stats.IsAlive;
            var gm = GameManager.Instance;
            bool canAct = alive && (gm == null || gm.Phase.Value != DayPhase.Result);

            // Öldüyse: izleyici modu
            if (stats != null && stats.State.Value == PlayerState.Dead)
            {
                Spectate();
                return;
            }
            if (spectating) EndSpectate();

            // Bakış
            if (CursorLocked)
            {
                var look = GameInput.Look() * lookSensitivity * GameSettings.Sensitivity;
                transform.Rotate(0f, look.x, 0f);
                pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
            }
            if (playerCamera != null)
            {
                bool hanging = stats != null && stats.Hold.Value == Restraint.Hanging;
                // V / orta tuş: arkaya bak (gövde yönü değişmez, koşarken arkaya bakılabilir)
                lookBack = Mathf.MoveTowards(lookBack, GameInput.LookBackHeld() && CursorLocked ? 1f : 0f, Time.deltaTime * 7f);
                float backYaw = Ease.OutCubic(lookBack) * 180f;
                // Baş aşağı asılıyken dünya ters döner ve hafifçe sallanır
                playerCamera.transform.localRotation = hanging
                    ? Quaternion.Euler(0f, backYaw, 0f) * Quaternion.Euler(pitch, 0f, 180f + Mathf.Sin(Time.time * 1.7f) * 8f)
                    : Quaternion.Euler(0f, backYaw, 0f) * Quaternion.Euler(pitch * (1f - lookBack * 0.6f), 0f, 0f);
                var lp = playerCamera.transform.localPosition;
                var holdNow = stats != null ? stats.Hold.Value : Restraint.None;
                float eye = holdNow == Restraint.Carried ? 1.1f : holdNow == Restraint.Cocooned ? 1.5f : !alive ? 0.4f : (IsCrouching ? 1.0f : 1.6f);
                lp.y = Mathf.Lerp(lp.y, eye - landingDip - Mathf.Abs(lean) * 0.08f, Time.deltaTime * 10f);
                landingDip = Mathf.MoveTowards(landingDip, 0f, Time.deltaTime * 1.5f);
                // Q / E: yandan bak (gövde yerinde kalır, kafa yana kayar ve hafif yatar)
                bool canLean = alive && holdNow == Restraint.None && CursorLocked;
                float leanTarget = canLean ? GameInput.Lean() : 0f;
                if (leanTarget != 0f)
                {
                    // Ağaç / kaya varsa kafayı içine sokma
                    var head = transform.position + Vector3.up * eye;
                    var side = transform.right * Mathf.Sign(leanTarget);
                    if (Physics.SphereCast(head, 0.18f, side, out var lh, leanDistance + 0.1f, ~0, QueryTriggerInteraction.Ignore)
                        && lh.collider.GetComponentInParent<PlayerController>() != this)
                        leanTarget *= Mathf.Clamp01((lh.distance - 0.05f) / leanDistance);
                }
                lean = Mathf.MoveTowards(lean, leanTarget, Time.deltaTime * 5f);
                float leanE = Mathf.Sign(lean) * Ease.OutCubic(Mathf.Abs(lean));
                lp.x = leanE * leanDistance;
                if (Mathf.Abs(leanE) > 0.001f && !hanging)
                    playerCamera.transform.localRotation = playerCamera.transform.localRotation * Quaternion.Euler(0f, 0f, -leanE * 14f);
                if (shake > 0.001f)
                {
                    float tt = Time.time * 35f;
                    lp.x += (Mathf.PerlinNoise(tt, 0f) - 0.5f) * shake * 0.5f;
                    lp.y += (Mathf.PerlinNoise(0f, tt) - 0.5f) * shake * 0.5f;
                    playerCamera.transform.localRotation *= Quaternion.Euler((Mathf.PerlinNoise(tt, 7f) - 0.5f) * shake * 6f, 0f, (Mathf.PerlinNoise(3f, tt) - 0.5f) * shake * 4f);
                    shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 2.5f);
                }
                playerCamera.transform.localPosition = lp;
                if (Time.time >= nextLookSync)
                {
                    var f = playerCamera.transform.forward;
                    if (Vector3.Angle(f, LookDir.Value) > 1.5f) { LookDir.Value = f; nextLookSync = Time.time + 0.05f; }
                }
            }

            // Kapan / canavar sırtı / koza: yürüyemez, sadece etrafa bakar
            var hold = stats != null ? stats.Hold.Value : Restraint.None;
            if (hold == Restraint.Carried)
            {
                Stamina = Mathf.Min(maxStamina, Stamina + staminaRegenPerSecond * 0.35f * Time.deltaTime);
                FollowCarrier();
                if (Noise.Value != 0f) Noise.Value = 0f;
                return;
            }
            if (hold == Restraint.Hanging || hold == Restraint.InPit)
            {
                // Sunucunun koyduğu yerde sabit kal (asılı / çukur dibinde)
                cc.enabled = false;
                verticalVelocity = 0f;
                if (Noise.Value != 0f) Noise.Value = 0f;
                Stamina = Mathf.Min(maxStamina, Stamina + staminaRegenPerSecond * 0.5f * Time.deltaTime);
                return;
            }
            if (!cc.enabled) cc.enabled = true;
            if (hold != Restraint.None) canAct = false;

            // Hareket
            Vector2 input = canAct ? GameInput.Move() : Vector2.zero;

            // Çömelme: basılı tut. Üstte engel varsa ayağa kalkılmaz.
            bool wantCrouch = canAct && (GameInput.CrouchHeld() || TestForceCrouch);
            if (!wantCrouch && IsCrouching)
            {
                var top = transform.position + Vector3.up * (crouchHeight - 0.1f);
                if (Physics.SphereCast(top, cc.radius * 0.9f, Vector3.up, out _, standHeight - crouchHeight + 0.1f, ~0, QueryTriggerInteraction.Ignore))
                    wantCrouch = true;
            }
            if (wantCrouch != IsCrouching)
            {
                crouchLocal = wantCrouch;
                if (CrouchedNet.Value != wantCrouch) CrouchedNet.Value = wantCrouch;
                cc.height = IsCrouching ? crouchHeight : standHeight;
                cc.center = new Vector3(0f, cc.height / 2f, 0f);
            }

            // Kütük taşıma: büyük kütük tek başına çok ağır
            var carried = Log.CarriedBy(OwnerClientId);
            bool heavy = carried != null && carried.IsBig && carried.Helpers.Value == 0;
            float carryMult = carried == null ? 1f : (carried.IsBig ? (heavy ? 0.4f : 0.85f) : 0.9f);

            bool wantsSprint = canAct && !IsCrouching && !heavy && GameInput.Sprint() && input.y > 0.1f && Stamina > 1f;
            float speed = (IsCrouching ? crouchSpeed : (wantsSprint ? sprintSpeed : walkSpeed)) * carryMult;

            Vector3 move = (transform.right * input.x + transform.forward * input.y);
            if (move.sqrMagnitude > 1f) move.Normalize();
            move *= speed;

            bool grounded = cc.isGrounded;
            if (grounded && !wasGrounded && verticalVelocity < -6f)
                landingDip = Mathf.Clamp(-verticalVelocity * 0.02f, 0.05f, 0.25f);
            wasGrounded = grounded;
            if (grounded && verticalVelocity < 0f) verticalVelocity = -2f;

            // Zıplama
            var rule = gm != null ? gm.CurrentRule : null;
            float gMult = rule != null ? rule.gravityMultiplier : 1f;
            if (canAct && grounded && !IsCrouching && !heavy && GameInput.JumpDown() && Stamina >= jumpStaminaCost)
            {
                // Zıplama hızı normal yerçekimine göre: düşük yerçekiminde çok daha yükseğe çıkılır
                verticalVelocity = Mathf.Sqrt(2f * -gravity * jumpHeight);
                Stamina -= jumpStaminaCost;
                MakeNoise(0.6f, 0.4f);
            }
            verticalVelocity += gravity * gMult * Time.deltaTime;
            move += knockback;
            knockback = Vector3.MoveTowards(knockback, Vector3.zero, (grounded ? 14f : 4f) * Time.deltaTime);
            move.y = verticalVelocity;
            if (cc.enabled) cc.Move(move * Time.deltaTime);

            // Dayanıklılık
            bool moving = input.sqrMagnitude > 0.01f;
            MoveSpeedNormalized = Mathf.MoveTowards(MoveSpeedNormalized, !moving ? 0f : (wantsSprint ? 1f : 0.5f), Time.deltaTime * 4f);
            if (wantsSprint && moving) Stamina = Mathf.Max(0f, Stamina - sprintCostPerSecond * Time.deltaTime);
            else Stamina = Mathf.Min(maxStamina, Stamina + staminaRegenPerSecond * Time.deltaTime);

            // Gürültü: koşmak 1.0, yürümek 0.3, durmak 0
            float noise = !moving ? 0f : (wantsSprint ? 1f : (IsCrouching ? 0.08f : 0.3f));
            if (Time.time < noiseSpikeUntil) noise = Mathf.Max(noise, noiseSpikeLevel);
            if (Mathf.Abs(Noise.Value - noise) > 0.05f) Noise.Value = noise;
            byte gait = (byte)(!moving || !cc.isGrounded ? 0 : wantsSprint ? 3 : IsCrouching ? 1 : 2);
            if (Gait.Value != gait) Gait.Value = gait;
        }

        // ---------- İzleyici modu ----------

        bool spectating;
        int spectateIndex;
        float specYaw, specPitch = 15f;

        /// <summary>İzlenen oyuncu (HUD için).</summary>
        public static PlayerStats SpectateTarget { get; private set; }

        void Spectate()
        {
            if (!spectating)
            {
                spectating = true;
                cc.enabled = false;
                specYaw = transform.eulerAngles.y;
            }
            if (Noise.Value != 0f) Noise.Value = 0f;

            var targets = PlayerStats.All.FindAll(p => p != null && p != stats && p.State.Value != PlayerState.Dead);
            if (targets.Count == 0) { SpectateTarget = null; return; }
            if (GameInput.PrimaryDown() || GameInput.JumpDown()) spectateIndex++;
            spectateIndex = ((spectateIndex % targets.Count) + targets.Count) % targets.Count;
            var target = targets[spectateIndex];
            SpectateTarget = target;

            if (CursorLocked)
            {
                var look = GameInput.Look() * lookSensitivity * GameSettings.Sensitivity;
                specYaw += look.x;
                specPitch = Mathf.Clamp(specPitch - look.y, -20f, 70f);
            }
            if (playerCamera == null) return;

            var head = target.transform.position + Vector3.up * 1.7f;
            var rot = Quaternion.Euler(specPitch, specYaw, 0f);
            var dir = rot * Vector3.back;
            float dist = 4.5f;
            if (Physics.SphereCast(head, 0.25f, dir, out var hit, dist, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<PlayerStats>() != target)
                dist = Mathf.Max(0.6f, hit.distance - 0.1f);

            // Kendi (görünmez) gövdemiz izlenenle birlikte dolaşsın: ses dinleyici ve ağ konumu yakında kalsın
            transform.position = target.transform.position;
            playerCamera.transform.SetPositionAndRotation(head + dir * dist, rot);
        }

        void EndSpectate()
        {
            spectating = false;
            SpectateTarget = null;
            if (playerCamera != null)
            {
                playerCamera.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                playerCamera.transform.localRotation = Quaternion.identity;
            }
            cc.enabled = true;
        }

        float underSince = -1f;
        float lookBack;
        float lean;
        public float leanDistance = 0.6f;
        /// <summary>-1 sola, 1 sağa yan bakış.</summary>
        public float Lean => lean;

        /// <summary>Çukur dışında zeminin belirgin altına inen oyuncuyu (delikten kaçma vb.) güvenli yere çıkarır.</summary>
        void UnderGroundSafety()
        {
            var t = Terrain.activeTerrain;
            if (t == null || stats == null) return;
            var hold = stats.Hold.Value;
            if (hold == Restraint.InPit || hold == Restraint.Carried || hold == Restraint.Hanging || hold == Restraint.Cocooned) { underSince = -1f; return; }
            float ground = t.SampleHeight(transform.position) + t.transform.position.y;
            if (transform.position.y > ground - 1.2f) { underSince = -1f; return; }
            if (underSince < 0f) { underSince = Time.time; return; }
            if (Time.time - underSince < 0.3f) return;
            // Yakında açık çukur varsa onun kenarına, yoksa olduğu yerin üstüne çık
            var pos = transform.position;
            foreach (var trap in BearTrap.All)
            {
                if (trap == null || !trap.PitOpen) continue;
                var d = pos - trap.transform.position; d.y = 0f;
                if (d.magnitude < trap.pitRadius + 1.2f)
                {
                    var dir = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
                    pos = trap.transform.position + dir * (trap.pitRadius + 1.6f);
                }
            }
            pos.y = t.SampleHeight(pos) + t.transform.position.y + 0.4f;
            Teleport(pos);
            underSince = -1f;
        }

        /// <summary>Sahip: taşınırken canavarın sırtında dur, çırpınırken sallan.</summary>
        void FollowCarrier()
        {
            cc.enabled = false;
            verticalVelocity = 0f;
            var nm = NetworkManager;
            if (nm == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(stats.HoldObject.Value, out var no)) return;
            var carrier = no.GetComponent<Carrier>();
            if (carrier == null) return;
            var target = carrier.BackPoint + Vector3.up * (Mathf.Sin(Time.time * 9f) * 0.06f);
            transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * 12f);
        }

        /// <summary>Kısa süreli gürültü (ağaç kesmek gibi).</summary>
        public void MakeNoise(float level, float duration)
        {
            noiseSpikeLevel = level;
            noiseSpikeUntil = Time.time + duration;
        }

        /// <summary>Sunucu çağırır: oyuncuyu savurur (devrilen ağaç gibi).</summary>
        public void KnockbackFromServer(Vector3 impulse)
        {
            if (IsServer) KnockbackRpc(impulse);
        }

        [Rpc(SendTo.Owner)]
        void KnockbackRpc(Vector3 impulse)
        {
            knockback += new Vector3(impulse.x, 0f, impulse.z);
            verticalVelocity = Mathf.Max(verticalVelocity, impulse.y);
            AddShake(0.45f);
        }

        public void Teleport(Vector3 position)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.position = position;
            verticalVelocity = 0f;
            cc.enabled = was;
        }
    }
}
