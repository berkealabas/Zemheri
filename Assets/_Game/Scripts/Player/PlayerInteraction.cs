using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Toplama, su alma, içme, yeme, inşa ve diriltme. Girdiyi sahibi okur,
    /// her işlem sunucuya istek (Rpc) olarak gider ve sunucu doğrular.
    /// </summary>
    public class PlayerInteraction : NetworkBehaviour
    {
        public float reach = 3.5f;
        public float gatherCooldown = 0.45f;
        public float reviveSeconds = 5f;
        public float buildCooldown = 0.45f;
        public float drinkAmount = 40f;
        public float eatHeal = 20f;

        /// <summary>HUD'da gösterilen etkileşim ipucu.</summary>
        public string Prompt { get; private set; } = "";
        public float ReviveProgress { get; private set; }
        public StructureType? BuildMode { get; private set; }

        PlayerController controller;
        PlayerStats stats;
        float nextGather;
        float buildYaw;
        GameObject ghost;
        bool ghostValid;
        Vector3 ghostPos;
        ToolViewModel tool;
        Log helpingLog;
        float nextRescueTick, nextStruggle, nextAttack, nextGrab;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner && controller != null && controller.Cam != null)
                tool = ToolViewModel.Create(controller.Cam, controller);
        }

        public override void OnNetworkDespawn()
        {
            if (ghost != null) Destroy(ghost);
            if (tool != null) Destroy(tool.gameObject);
        }

        void Update()
        {
            if (!IsOwner) return;
            Prompt = "";
            rescueVisible = false;

            var gm = GameManager.Instance;
            bool playing = gm != null && gm.IsPlaying;
            var carrying = Log.CarriedBy(OwnerClientId);
            if (helpingLog != null && (!helpingLog.IsSpawned || !helpingLog.IsCarried || Vector3.Distance(helpingLog.transform.position, transform.position) > helpingLog.helperRange))
                helpingLog = null;
            // Kaçış turunda balta yok (ağaç kesilmiyor); vuruşlar çıplak elle
            if (tool != null) tool.SetVisible(gm != null && !gm.IsRun && stats != null && stats.IsAlive && !BuildMode.HasValue && carrying == null && helpingLog == null);
            if (!playing || stats == null || !stats.IsAlive || controller.Cam == null)
            {
                ReviveProgress = 0f;
                SetBuildMode(null);
                return;
            }

            // İmleç serbestse tıklama sadece imleci kilitler
            if (!controller.CursorLocked)
            {
                if (GameInput.PrimaryDown() && !HauntJournal.IsOpen && !GameHUD.Paused) PlayerController.LockCursor(true);
                return;
            }

            // Kapanda / canavar sırtında / kozada
            var myHold = stats.Hold.Value;
            if (myHold != Restraint.None)
            {
                if (carrying != null) carrying.Drop(Vector3.zero);
                SetBuildMode(null);
                HandleHeld(myHold);
                return;
            }

            // Kütük taşıyorsa: bırak ya da fırlat
            if (carrying != null)
            {
                SetBuildMode(null);
                bool heavy = carrying.IsBig && carrying.Helpers.Value == 0;
                string goal = carrying.IsSoul ? "Kamyona götür, arkadaşın dirilsin"
                            : carrying.IsPart && carrying.partName == "Anahtar" ? "Avcı kulübesinin kapısına götür"
                        : carrying.IsPart ? "Kamyonun yanına götür ve bırak"
                            : "Odun yığınına götür";
                Prompt = (heavy ? "ÇOK AĞIR! Biri yardım etsin  ·  " : "") + "E: bırak  ·  Sol tık: fırlat  ·  " + goal;
                if (GameInput.InteractDown() || GameInput.SecondaryDown()) { carrying.Drop(Vector3.zero); nextGrab = Time.time + 0.6f; }
                else if (GameInput.PrimaryDown()) { carrying.Drop(controller.Cam.transform.forward); nextGrab = Time.time + 1.2f; }
                return;
            }
            // Başkasının büyük kütüğüne yardım ediyorsa
            if (helpingLog != null)
            {
                Prompt = "Taşımaya yardım ediyorsun  ·  yanında kal  ·  E: bırak";
                if (GameInput.InteractDown() || GameInput.SecondaryDown()) { helpingLog.ReleaseRpc(); helpingLog = null; }
                return;
            }

            if (!gm.IsRun) HandleBuildInput();
            else if (BuildMode.HasValue) SetBuildMode(null);
            if (BuildMode.HasValue)
            {
                UpdateGhost();
                return;
            }

            if (!gm.IsRun)
            {
                if (GameInput.DrinkDown()) DrinkRpc();
                if (GameInput.EatDown()) EatRpc();
            }

            var cam = controller.Cam.transform;
            if (!Physics.Raycast(cam.position, cam.forward, out var hit, reach, ~0, QueryTriggerInteraction.Collide))
            {
                ReviveProgress = 0f;
                return;
            }

            // Kapandaki ya da kozadaki arkadaş: basılı tutarak kurtar; sırtta taşınan: canavara vur
            var held = hit.collider.GetComponentInParent<PlayerStats>();
            if (held != null && held != stats && held.Hold.Value != Restraint.None)
            {
                if (held.Hold.Value == Restraint.Carried)
                {
                    Prompt = $"Sol tık: Tepegöz'e vur! ({held.DisplayName} sırtında) · ya da fenerle gözüne tut";
                    if (GameInput.PrimaryDown() && Time.time >= nextAttack &&
                        NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(held.HoldObject.Value, out var cno))
                    {
                        nextAttack = Time.time + 0.5f;
                        if (tool != null) tool.Swing();
                        AttackRpc(cno);
                    }
                    return;
                }
                RescueGame(held, held.Hold.Value switch
                {
                    Restraint.Trapped => "KAPANI AÇ",
                    Restraint.Hanging => "İPİ KES",
                    Restraint.InPit => "YUKARI ÇEK",
                    _ => $"KOZAYI YIRT  ·  {Mathf.CeilToInt(held.HoldTimeLeft.Value)} sn"
                });
                return;
            }

            // Canavar: sol tıkla vur
            var mon = hit.collider.GetComponentInParent<Monster>();
            if (mon != null)
            {
                Prompt = mon is Carrier ? "Sol tık: Vur (sırtında biri varsa 2 vuruşta düşürür)"
                       : mon is Scavenger ? "Sol tık: Hortlak'a vur! (geri çekilir, arkadaşına zaman kazandırır)"
                       : "Sol tık: Vur (dikkat, sese gelir!)";
                if (GameInput.PrimaryDown() && Time.time >= nextAttack)
                {
                    nextAttack = Time.time + 0.5f;
                    if (tool != null) tool.Swing();
                    AttackRpc(mon.NetworkObject);
                }
                return;
            }

            // Yerdeki oyuncu: basılı tutarak kaldır
            var other = hit.collider.GetComponentInParent<PlayerStats>();
            if (other != null && other != stats && other.State.Value == PlayerState.Downed)
            {
                RescueGame(other, $"{other.DisplayName.ToUpper()} YERDE — KALDIR");
                return;
            }
            ReviveProgress = 0f;

            // Kütük: al ya da taşımaya yardım et
            var log = hit.collider.GetComponentInParent<Log>();
            if (log != null)
            {
                if (!log.IsCarried)
                {
                    Prompt = log.IsSoul ? "E: Ruhu al (kamyona götür, arkadaşın dirilsin)"
                           : log.IsPart ? (log.IsBig ? $"E: {log.partName} kaldır (çok ağır, iki kişiyle taşıyın)" : $"E: {log.partName} al")
                           : log.IsBig ? "E: Büyük kütüğü kaldır (tek başına çok ağır)" : "E: Kütüğü al";
                    if (GameInput.InteractDown() && Time.time >= nextGrab) { log.GrabRpc(); nextGrab = Time.time + 0.4f; }
                }
                else if (log.IsBig && !log.CarriedByLocal)
                {
                    Prompt = "E: Taşımaya yardım et";
                    if (GameInput.InteractDown()) { log.GrabRpc(); helpingLog = log; }
                }
                return;
            }

            // Demir çivi kutusu
            if (gm.IsRun && hit.collider.GetComponentInParent<IronBox>() != null)
            {
                Prompt = stats.HasIron.Value ? "Cebinde zaten bir demir çivi var." : "E: Demir çivi al (Albastı demirden korkar)";
                if (!stats.HasIron.Value && GameInput.InteractDown()) TakeIronRpc();
                return;
            }
            // Kaza yapmış araba: E basılı tutarak benzin çek (gürültülü)
            if (gm.IsRun && hit.collider.GetComponentInParent<SiphonPoint>() != null)
            {
                if (gm.GasSiphoned.Value) { Prompt = "Deposu boş. Benzin bidonu yanında olmalı."; siphon = 0f; return; }
                Prompt = $"E (basılı): Benzin çek ({Mathf.RoundToInt(siphon * 100f)}%)  ·  GÜRÜLTÜ YAPAR, biri nöbet tutsun!";
                if (GameInput.InteractHeld())
                {
                    siphon += Time.deltaTime / siphonSeconds;
                    if (Time.time >= nextSiphonNoise) { nextSiphonNoise = Time.time + 0.5f; controller.MakeNoise(0.75f, 0.6f); GameAudio.Play("rustle", transform.position, 0.5f, 0.3f); }
                    if (siphon >= 1f) { siphon = 0f; SiphonRpc(); }
                }
                else siphon = Mathf.Max(0f, siphon - Time.deltaTime * 0.3f);
                return;
            }
            // Kulübenin kilitli kapısı
            if (gm.IsRun && !gm.CabinUnlocked.Value && hit.collider.GetComponentInParent<CabinDoor>() != null)
            {
                Prompt = "Kilitli. Avcının düşürdüğü anahtarı bul ve buraya getir.";
                return;
            }

            // Yarım kalmış yapı: basılı tutarak çekiçle inşa et
            var site = hit.collider.GetComponentInParent<Structure>();
            if (site != null && !site.IsComplete)
            {
                Prompt = $"Sol tık (basılı): {Names.Of(site.type)} inşa et  ({site.Work.Value}/{site.workRequired})";
                if (GameInput.PrimaryHeld() && Time.time >= nextGather)
                {
                    nextGather = Time.time + buildCooldown;
                    controller.MakeNoise(0.6f, 0.5f);
                    if (tool != null) tool.Swing();
                    BuildHitRpc(site.NetworkObject);
                }
                return;
            }

            var node = hit.collider.GetComponentInParent<ResourceNode>();
            if (node != null && gm.IsRun && node.yields != ResourceType.Food) node = null; // kaçış turunda ağaç/taş kesilmez
            if (node != null && !node.IsDepleted)
            {
                // Ağaç ve taş: sol tıkla (basılı tut) vur; yiyecek: E
                bool swing = node.yields == ResourceType.Wood || node.yields == ResourceType.Stone;
                if (gm.IsRun && node.yields == ResourceType.Food)
                {
                    bool full = stats.Health.Value >= PlayerStats.MaxHealth - 0.5f;
                    Prompt = full ? $"Böğürtlen çalısı ({node.Remaining.Value})  ·  canın dolu"
                                  : $"E: Böğürtlen ye (+{Mathf.RoundToInt(berryHeal)} can)  ·  {node.Remaining.Value} kaldı";
                    if (!full && GameInput.InteractDown() && Time.time >= nextGather)
                    {
                        nextGather = Time.time + 0.6f;
                        controller.MakeNoise(node.gatherNoise, 0.4f);
                        EatBerryRpc(node.NetworkObject);
                    }
                    return;
                }
                Prompt = node.yields == ResourceType.Wood
                    ? $"Sol tık (basılı): Ağacı kes ({node.Remaining.Value} vuruş)  ·  dikkat, devrilince ezer!"
                    : swing ? $"Sol tık (basılı): {Names.Of(node.yields)} kır ({node.Remaining.Value})"
                    : $"Sol tık (basılı): {Names.Of(node.yields)} topla ({node.Remaining.Value})";
                if (GameInput.PrimaryHeld() && Time.time >= nextGather)
                {
                    nextGather = Time.time + gatherCooldown;
                    controller.MakeNoise(node.gatherNoise, 0.6f);
                    if (tool != null && node.yields != ResourceType.Food) tool.Swing();
                    GatherRpc(node.NetworkObject);
                }
                return;
            }

            var purifier = hit.collider.GetComponentInParent<WaterPurifier>();
            if (purifier != null && purifier.Ready)
            {
                Prompt = $"E: Arıtılmış suyu al ({purifier.Stored.Value})";
                if (GameInput.InteractDown()) CollectPurifierRpc(purifier.NetworkObject);
                return;
            }

            if (hit.collider.GetComponentInParent<WaterSource>() != null)
            {
                Prompt = "E: Su doldur";
                if (GameInput.InteractDown()) CollectWaterRpc();
            }
        }

        // ---------- Tutulma ----------

        void HandleHeld(Restraint hold)
        {
            switch (hold)
            {
                case Restraint.Trapped:
                    // Kendi kendine kurtulma: TrapMinigame (ibre kırmızıdayken E)
                    Prompt = $"KAPANDASIN!  Arkadaşların açabilir ({Mathf.RoundToInt(stats.ReleaseProgress.Value * 100f)}%)";
                    break;
                case Restraint.Carried:
                    Prompt = controller.Stamina >= 4f
                        ? "TAŞINIYORSUN!  Space / Sol tık'a hızlı bas: ÇIRPIN, onu yavaşlat!  Arkadaşların ona vurmalı"
                        : "TAŞINIYORSUN!  Gücün kalmadı, biraz bekle...  Arkadaşların ona vurmalı";
                    if ((GameInput.JumpDown() || GameInput.PrimaryDown()) && Time.time >= nextStruggle)
                    {
                        nextStruggle = Time.time + 0.07f;
                        float strength = controller.Stamina / controller.maxStamina;
                        if (controller.SpendStamina(4f))
                        {
                            stats.StruggleRpc(strength);
                            controller.AddShake(0.05f + 0.1f * strength);
                        }
                    }
                    break;
                case Restraint.Hanging:
                    Prompt = $"BAŞ AŞAĞI ASILDIN!  Mini oyunla ipi kes ya da arkadaşın indirsin · Hortlak {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} sn";
                    break;
                case Restraint.InPit:
                    Prompt = $"ÇUKURDASIN!  Mini oyunla tırman ya da arkadaşın çeksin · Hortlak {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} sn";
                    break;
                case Restraint.Cocooned:
                    Prompt = $"KOZADASIN!  {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} sn  ·  Arkadaşların ine gelip yırtmalı";
                    break;
            }
        }

        // ---------- Kurtarma mini oyunu (tek atış) ----------

        const float RescueZone = 0.1f;      // kırmızı bölge genişliği (çubuğun %10'u)
        const float RescueSpeed = 3.0f;     // ibre hızı (çubuk/sn)
        // Koza: kendi kurtulma oyunu gibi 3 isabet, 3 kademe
        static readonly float[] CocoonSpeeds = { 1.7f, 2.0f, 2.3f };
        static readonly float[] CocoonZones = { 0.2f, 0.17f, 0.14f };
        float rZoneW = RescueZone;
        int rStage = -1;
        const float RescueMissWait = 0.8f;  // ıskadan sonra bekleme
        PlayerStats rescueTarget;
        bool rescueVisible;
        float rNeedle, rDir = 1f, rZone, rLockUntil, rFlash, rSentAt;
        bool rFlashGood;
        string rTitle = "";
        Font rFont;

        void RescueGame(PlayerStats target, string title)
        {
            rescueVisible = true;
            bool multi = target.Hold.Value == Restraint.Cocooned;
            int stage = multi ? Mathf.Clamp(Mathf.FloorToInt(target.ReleaseProgress.Value / 0.33f + 0.01f), 0, 2) : -1;
            float speed = multi ? CocoonSpeeds[stage] : RescueSpeed;
            rZoneW = multi ? CocoonZones[stage] : RescueZone;
            if (multi && stage != rStage) { rZone = Random.Range(0.25f, 0.9f); rSentAt = -10f; }
            rStage = stage;
            rTitle = multi ? $"{title}  ·  {stage}/3" : title;
            if (target != rescueTarget)
            {
                rescueTarget = target;
                rNeedle = 0f; rDir = 1f; rLockUntil = 0f; rSentAt = -10f;
                rZone = Random.Range(0.3f, 0.9f);
            }
            rNeedle += rDir * speed * Time.deltaTime;
            if (rNeedle > 1f) { rNeedle = 1f; rDir = -1f; }
            if (rNeedle < 0f) { rNeedle = 0f; rDir = 1f; }

            if (Time.time < rLockUntil) { Prompt = "Iskaladın! Bir saniye..."; return; }
            Prompt = $"{title}: ibre kırmızıdayken SOL TIK";
            if (!GameInput.PrimaryDown() || Time.time - rSentAt < (multi ? 0.25f : 0.6f)) return;

            bool ok = Mathf.Abs(rNeedle - rZone) <= rZoneW / 2f + 0.012f;
            rFlash = Time.time; rFlashGood = ok;
            if (ok)
            {
                rSentAt = Time.time;
                HelperRescueRpc(target.NetworkObject);
                GameAudio.Play("click", null, 1f);
                if (tool != null) tool.Swing();
            }
            else
            {
                rLockUntil = Time.time + RescueMissWait;
                rZone = Random.Range(0.3f, 0.9f);
                GameAudio.Play("fail", null, 0.6f);
                controller.AddShake(0.15f);
            }
        }

        void OnGUI()
        {
            if (!IsOwner || !rescueVisible || rescueTarget == null || Event.current.type != EventType.Repaint) return;
            if (rFont == null) rFont = Resources.Load<Font>("Fonts/BarlowCondensed-Bold");
            var white = Texture2D.whiteTexture;
            float W = Screen.width, H = Screen.height, s = H / 1080f;
            float bw = 440 * s, bh = 28 * s;
            var bar = new Rect(W / 2 - bw / 2, H * 0.62f, bw, bh);
            bool locked = Time.time < rLockUntil;

            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(bar.x - 6 * s, bar.y - 40 * s, bar.width + 12 * s, bar.height + 48 * s), white);
            GUI.color = locked ? new Color(0.18f, 0.18f, 0.2f, 1f) : new Color(0.27f, 0.27f, 0.3f, 1f);
            GUI.DrawTexture(bar, white);
            GUI.color = locked ? new Color(0.4f, 0.12f, 0.1f, 1f) : new Color(0.9f, 0.15f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(bar.x + (rZone - rZoneW / 2f) * bw, bar.y, rZoneW * bw, bh), white);
            GUI.color = locked ? new Color(1, 1, 1, 0.35f) : Color.white;
            GUI.DrawTexture(new Rect(bar.x + rNeedle * bw - 3 * s, bar.y - 5 * s, 6 * s, bh + 10 * s), white);
            if (Time.time - rFlash < 0.25f)
            {
                GUI.color = rFlashGood ? new Color(0.3f, 1f, 0.4f, 0.5f) : new Color(1f, 0.2f, 0.2f, 0.5f);
                GUI.DrawTexture(bar, white);
            }
            // ıska bekleme çubuğu
            if (locked)
            {
                float left = (rLockUntil - Time.time) / RescueMissWait;
                GUI.color = new Color(1f, 0.4f, 0.3f, 0.9f);
                GUI.DrawTexture(new Rect(bar.x, bar.y + bh + 3 * s, bw * left, 4 * s), white);
            }
            GUI.color = Color.white;
            var st = new GUIStyle { font = rFont, fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = new Color(1f, 0.85f, 0.5f);
            GUI.Label(new Rect(bar.x, bar.y - 38 * s, bw, 34 * s), rTitle, st);
        }

        [Rpc(SendTo.Server)]
        void HelperRescueRpc(NetworkObjectReference targetRef, RpcParams p = default)
        {
            if (!targetRef.TryGet(out var no)) return;
            var target = no.GetComponent<PlayerStats>();
            if (target == null || target == stats || !stats.IsAlive || stats.Hold.Value != Restraint.None) return;
            if (Vector3.Distance(transform.position, target.transform.position) > reach + 2f) return;
            bool wasDowned = target.State.Value == PlayerState.Downed && target.Hold.Value == Restraint.None;
            if (target.ServerHelperRescue(p.Receive.SenderClientId) && wasDowned)
                target.ToastFromServer($"{stats.DisplayName} seni ayağa kaldırdı.");
        }

        [Rpc(SendTo.Server)]
        void RescueTickRpc(NetworkObjectReference targetRef, RpcParams p = default)
        {
            if (!targetRef.TryGet(out var no)) return;
            var target = no.GetComponent<PlayerStats>();
            if (target == null) return;
            ulong helper = p.Receive.SenderClientId;
            if (target != stats && (!stats.IsAlive || stats.Hold.Value != Restraint.None)) return;
            if (Vector3.Distance(transform.position, target.transform.position) > reach + 1.5f) return;
            target.ServerRescueTick(helper);
        }

        [Rpc(SendTo.Server)]
        void AttackRpc(NetworkObjectReference monsterRef)
        {
            if (!stats.IsAlive || stats.Hold.Value != Restraint.None) return;
            if (!monsterRef.TryGet(out var no)) return;
            var m = no.GetComponent<Monster>();
            if (m == null || Vector3.Distance(transform.position, m.transform.position) > reach + 2.5f) return;
            m.ServerHit(stats);
            NoiseEvents.Emit(transform.position, 18f, stats);
        }

        // ---------- İnşa ----------

        void HandleBuildInput()
        {
            int slot = GameInput.BuildSlotDown();
            if (slot == 1) ToggleBuild(StructureType.Roof);
            else if (slot == 2) ToggleBuild(StructureType.Torch);
            else if (slot == 3) ToggleBuild(StructureType.WaterPurifier);
            if (GameInput.BuildCancelDown()) SetBuildMode(null);
            if (BuildMode.HasValue && GameInput.RotateDown()) buildYaw = (buildYaw + 45f) % 360f;
        }

        void ToggleBuild(StructureType t) => SetBuildMode(BuildMode == t ? null : t);

        void SetBuildMode(StructureType? t)
        {
            if (BuildMode == t) return;
            BuildMode = t;
            if (ghost != null) Destroy(ghost);
            ghost = null;
            if (t.HasValue) ghost = CreateGhost(t.Value);
        }

        GameObject CreateGhost(StructureType t)
        {
            var recipe = GameManager.Instance != null ? GameManager.Instance.Recipe(t) : null;
            if (recipe == null || recipe.prefab == null) return null;
            var g = Instantiate(recipe.prefab.gameObject);
            g.name = "BuildGhost";
            // Sadece görsel kalsın
            foreach (var b in g.GetComponentsInChildren<NetworkBehaviour>(true)) Destroy(b);
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var l in g.GetComponentsInChildren<Light>(true)) Destroy(l);
            foreach (var ls in g.GetComponentsInChildren<LightSource>(true)) Destroy(ls);
            Destroy(g.GetComponent<NetworkObject>());
            return g;
        }

        void UpdateGhost()
        {
            var gm = GameManager.Instance;
            var t = BuildMode.Value;
            var recipe = gm.Recipe(t);
            int wood = recipe?.wood ?? 0;
            int stone = recipe?.stone ?? 0;

            var cam = controller.Cam.transform;
            ghostValid = Physics.Raycast(cam.position, cam.forward, out var hit, gm.maxBuildDistance, ~0, QueryTriggerInteraction.Ignore)
                         && hit.normal.y > 0.6f;
            if (ghost != null)
            {
                ghost.SetActive(ghostValid);
                if (ghostValid)
                {
                    ghostPos = hit.point;
                    ghost.transform.SetPositionAndRotation(ghostPos, Quaternion.Euler(0, buildYaw, 0));
                }
            }

            bool afford = TeamInventory.Instance != null && TeamInventory.Instance.Has(wood, stone);
            Prompt = $"{Names.Of(t)} — {wood} odun{(stone > 0 ? $", {stone} taş" : "")}" +
                     (afford ? " | Sol tık: kur, R: döndür, Sağ tık: iptal" : " | Yetersiz kaynak, Sağ tık: iptal");

            if (ghostValid && afford && GameInput.PrimaryDown())
                BuildRpc(t, ghostPos, buildYaw);
        }

        // ---------- Sunucu istekleri ----------

        [Rpc(SendTo.Server)]
        void GatherRpc(NetworkObjectReference nodeRef)
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!nodeRef.TryGet(out var no)) return;
            var node = no.GetComponent<ResourceNode>();
            if (node == null || Vector3.Distance(node.transform.position, transform.position) > reach + 3f) return;

            var rule = gm.CurrentRule;
            float mult = rule != null ? rule.gatherMultiplier : 1f;
            // Kesirli çarpan: 1.5 => her toplamada 1, yarı ihtimalle 2
            int whole = Mathf.FloorToInt(mult);
            int amount = Mathf.Max(1, whole + (Random.value < mult - whole ? 1 : 0));

            if (node.yields == ResourceType.Wood)
            {
                // Ağaç: her vuruş gövdeyi biraz daha keser; son vuruşta devrilir ve kütüklere ayrılır
                if (node.Take(1) <= 0) return;
                NoiseEvents.Emit(transform.position, 24f, stats);
                node.ServerPlayHit(OwnerClientId, 0, transform.position);
                if (node.IsDepleted) gm.ServerFellTree(node, transform.position);
                return;
            }

            int taken = node.Take(amount);
            if (taken <= 0) return;
            TeamInventory.Instance.Add(node.yields, taken);
            gm.ReportGathered(node.yields, taken);
            node.ServerPlayHit(OwnerClientId, taken, transform.position);
        }

        public float berryHeal = 15f;
        public float siphonSeconds = 5f;
        float siphon, nextSiphonNoise;

        /// <summary>Günlükten takımın yaratık tahminini gönder.</summary>
        [Rpc(SendTo.Server)]
        public void GuessRpc(byte guess) => GameManager.Instance?.ServerSetGuess(guess, stats.DisplayName);

        [Rpc(SendTo.Server)]
        void TakeIronRpc()
        {
            if (!stats.IsAlive) return;
            foreach (var b in FindObjectsByType<IronBox>(FindObjectsSortMode.None))
                if (Vector3.Distance(b.transform.position, transform.position) < reach + 3f) { stats.HasIron.Value = true; ToastOwnerRpc("Demir çiviyi cebine koydun. Albastı sana bir kez dokunamaz."); return; }
        }

        [Rpc(SendTo.Server)]
        void SiphonRpc() => GameManager.Instance?.ServerSiphon(stats);

        [Rpc(SendTo.Server)]
        void EatBerryRpc(NetworkObjectReference nodeRef)
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive || stats.Hold.Value != Restraint.None) return;
            if (!nodeRef.TryGet(out var no)) return;
            var node = no.GetComponent<ResourceNode>();
            if (node == null || node.yields != ResourceType.Food || Vector3.Distance(node.transform.position, transform.position) > reach + 3f) return;
            if (node.Take(1) <= 0) return;
            stats.Heal(berryHeal * gm.TimeMul);
            node.ServerPlayHit(OwnerClientId, 0, transform.position);
            ToastOwnerRpc($"Böğürtlen yedin: +{Mathf.RoundToInt(berryHeal)} can");
        }

        [Rpc(SendTo.Server)]
        void CollectWaterRpc()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!WaterSource.AnyNear(transform.position, reach)) return;
            var rule = gm.CurrentRule;
            if (rule != null && rule.waterSourcesDry)
            {
                ToastOwnerRpc("Gölet kurumuş. Su Arıtıcı kur (3).");
                return;
            }
            TeamInventory.Instance.Add(ResourceType.Water, 1);
            gm.ReportGathered(ResourceType.Water, 1);
        }

        [Rpc(SendTo.Server)]
        void CollectPurifierRpc(NetworkObjectReference purifierRef)
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!purifierRef.TryGet(out var no)) return;
            var p = no.GetComponent<WaterPurifier>();
            if (p == null || Vector3.Distance(p.transform.position, transform.position) > reach + 3f) return;
            int n = p.Collect();
            if (n <= 0) { ToastOwnerRpc("Arıtıcı henüz su biriktirmedi."); return; }
            TeamInventory.Instance.Add(ResourceType.Water, n);
            gm.ReportGathered(ResourceType.Water, n);
        }

        [Rpc(SendTo.Server)]
        void DrinkRpc()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!TeamInventory.Instance.TryTake(ResourceType.Water, 1))
            {
                ToastOwnerRpc("Depoda su yok.");
                return;
            }
            stats.Drink(drinkAmount);
            gm.ReportDrink(OwnerClientId);
            ToastOwnerRpc($"Su içtin. Bugün: {gm.DrinksToday(OwnerClientId)}");
        }

        [Rpc(SendTo.Server)]
        void EatRpc()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!TeamInventory.Instance.TryTake(ResourceType.Food, 1))
            {
                ToastOwnerRpc("Depoda yiyecek yok.");
                return;
            }
            stats.Heal(eatHeal);
        }

        [Rpc(SendTo.Server)]
        void BuildRpc(StructureType type, Vector3 position, float yaw)
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            var error = gm.TryBuild(stats, type, position, yaw);
            if (error != null) ToastOwnerRpc(error);
        }

        [Rpc(SendTo.Server)]
        void BuildHitRpc(NetworkObjectReference siteRef)
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || !stats.IsAlive) return;
            if (!siteRef.TryGet(out var no)) return;
            var site = no.GetComponent<Structure>();
            if (site == null || Vector3.Distance(site.transform.position, transform.position) > reach + 3f) return;
            int work = 1;
            site.ServerAddWork(work, OwnerClientId, transform.position);
        }

        [Rpc(SendTo.Server)]
        void ReviveRpc(NetworkObjectReference targetRef)
        {
            if (!stats.IsAlive || !targetRef.TryGet(out var no)) return;
            var target = no.GetComponent<PlayerStats>();
            if (target == null || Vector3.Distance(target.transform.position, transform.position) > reach + 2f) return;
            if (target.Revive())
                target.ToastFromServer($"{stats.DisplayName} seni ayağa kaldırdı.");
        }

        // ---------- Sahibe mesaj ----------

        public void ToastOwner(string message)
        {
            if (IsServer) ToastOwnerRpc(message);
        }

        [Rpc(SendTo.Owner)]
        void ToastOwnerRpc(string message) => GameHUD.Toast(message);
    }
}
