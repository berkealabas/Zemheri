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
        public float doctorReviveSeconds = 2f;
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

            var gm = GameManager.Instance;
            bool playing = gm != null && gm.IsPlaying;
            var carrying = Log.CarriedBy(OwnerClientId);
            if (helpingLog != null && (!helpingLog.IsSpawned || !helpingLog.IsCarried || Vector3.Distance(helpingLog.transform.position, transform.position) > helpingLog.helperRange))
                helpingLog = null;
            if (tool != null) tool.SetVisible(stats != null && stats.IsAlive && !BuildMode.HasValue && carrying == null && helpingLog == null);
            if (!playing || stats == null || !stats.IsAlive || controller.Cam == null)
            {
                ReviveProgress = 0f;
                SetBuildMode(null);
                return;
            }

            // İmleç serbestse tıklama sadece imleci kilitler
            if (!controller.CursorLocked)
            {
                if (GameInput.PrimaryDown()) PlayerController.LockCursor(true);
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
                            : carrying.IsPart ? "Kamyonun yanına götür ve bırak"
                            : "Odun yığınına götür";
                Prompt = (heavy ? "ÇOK AĞIR! Biri yardım etsin  ·  " : "") + "E: bırak  ·  Sol tık: fırlat  ·  " + goal;
                if (GameInput.InteractDown()) { carrying.Drop(Vector3.zero); nextGrab = Time.time + 0.6f; }
                else if (GameInput.PrimaryDown()) { carrying.Drop(controller.Cam.transform.forward); nextGrab = Time.time + 1.2f; }
                return;
            }
            // Başkasının büyük kütüğüne yardım ediyorsa
            if (helpingLog != null)
            {
                Prompt = "Taşımaya yardım ediyorsun  ·  yanında kal  ·  E: bırak";
                if (GameInput.InteractDown()) { helpingLog.ReleaseRpc(); helpingLog = null; }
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
                    Prompt = $"Sol tık: Taşıyıcıya vur! ({held.DisplayName} sırtında)";
                    if (GameInput.PrimaryDown() && Time.time >= nextAttack &&
                        NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(held.HoldObject.Value, out var cno))
                    {
                        nextAttack = Time.time + 0.5f;
                        if (tool != null) tool.Swing();
                        AttackRpc(cno);
                    }
                    return;
                }
                int pct = Mathf.RoundToInt(held.ReleaseProgress.Value * 100f);
                Prompt = held.Hold.Value switch
                {
                    Restraint.Trapped => $"E (basılı): Kapanı aç — iki kişiyle çok daha hızlı  ({pct}%, {held.Rescuers.Value} kişi)",
                    Restraint.Hanging => $"E (basılı): İpi kes  ({pct}%)",
                    Restraint.InPit => $"E (basılı): Yukarı çek  ({pct}%)",
                    _ => $"E (basılı): Kozayı yırt  ({pct}%)  ·  {Mathf.CeilToInt(held.HoldTimeLeft.Value)} sn kaldı"
                };
                if (GameInput.InteractHeld() && Time.time >= nextRescueTick)
                {
                    nextRescueTick = Time.time + 0.1f;
                    RescueTickRpc(held.NetworkObject);
                }
                return;
            }

            // Canavar: sol tıkla vur
            var mon = hit.collider.GetComponentInParent<Monster>();
            if (mon != null)
            {
                Prompt = mon is Carrier ? "Sol tık: Vur (sırtında biri varsa 3 vuruşta düşürür)" : "Sol tık: Vur (dikkat, sese gelir!)";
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
                float need = stats.Role.Value == PlayerRole.Doktor ? doctorReviveSeconds : reviveSeconds;
                Prompt = $"{other.DisplayName} yerde — kaldırmak için E basılı tut";
                if (GameInput.InteractHeld())
                {
                    ReviveProgress += Time.deltaTime / need;
                    if (ReviveProgress >= 1f)
                    {
                        ReviveProgress = 0f;
                        ReviveRpc(other.NetworkObject);
                    }
                }
                else ReviveProgress = 0f;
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
                    if (GameInput.InteractDown() && Time.time >= nextGrab) log.GrabRpc();
                }
                else if (log.IsBig && !log.CarriedByLocal)
                {
                    Prompt = "E: Taşımaya yardım et";
                    if (GameInput.InteractDown()) { log.GrabRpc(); helpingLog = log; }
                }
                return;
            }

            // Yarım kalmış yapı: basılı tutarak çekiçle inşa et
            var site = hit.collider.GetComponentInParent<Structure>();
            if (site != null && !site.IsComplete)
            {
                Prompt = $"E (basılı): {Names.Of(site.type)} inşa et  ({site.Work.Value}/{site.workRequired})";
                if (GameInput.InteractHeld() && Time.time >= nextGather)
                {
                    nextGather = Time.time + buildCooldown;
                    controller.MakeNoise(0.6f, 0.5f);
                    if (tool != null) tool.Swing();
                    BuildHitRpc(site.NetworkObject);
                }
                return;
            }

            var node = hit.collider.GetComponentInParent<ResourceNode>();
            if (node != null && !node.IsDepleted)
            {
                // Ağaç ve taş: sol tıkla (basılı tut) vur; yiyecek: E
                bool swing = node.yields == ResourceType.Wood || node.yields == ResourceType.Stone;
                Prompt = node.yields == ResourceType.Wood
                    ? $"Sol tık (basılı): Ağacı kes ({node.Remaining.Value} vuruş)  ·  dikkat, devrilince ezer!"
                    : swing ? $"Sol tık (basılı): {Names.Of(node.yields)} kır ({node.Remaining.Value})"
                    : $"E: {Names.Of(node.yields)} topla ({node.Remaining.Value})";
                if ((swing ? GameInput.PrimaryHeld() : GameInput.InteractHeld()) && Time.time >= nextGather)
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
                    Prompt = $"KAPANDASIN!  Arkadaşların E ile açabilir ({Mathf.RoundToInt(stats.ReleaseProgress.Value * 100f)}%)";
                    break;
                case Restraint.Carried:
                    Prompt = controller.Stamina >= 4f
                        ? "TAŞINIYORSUN!  Space / E / Sol tık'a hızlı bas: ÇIRPIN! (dayanıklılık harcar)"
                        : "TAŞINIYORSUN!  Gücün kalmadı, biraz bekle...";
                    if ((GameInput.JumpDown() || GameInput.InteractDown() || GameInput.PrimaryDown()) && Time.time >= nextStruggle)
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
                    Prompt = $"BAŞ AŞAĞI ASILDIN!  Arkadaşın E ile ipi kesmeli · ip {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} sn sonra kopar";
                    break;
                case Restraint.InPit:
                    Prompt = controller.Stamina >= 8f
                        ? $"ÇUKURDASIN!  Space'e bas: tırman ({Mathf.RoundToInt(stats.ReleaseProgress.Value * 100f)}%) · arkadaşın E ile çekebilir"
                        : "ÇUKURDASIN!  Gücün kalmadı, biraz soluklan...";
                    if (GameInput.JumpDown() && Time.time >= nextStruggle)
                    {
                        nextStruggle = Time.time + 0.12f;
                        float strength = controller.Stamina / controller.maxStamina;
                        if (controller.SpendStamina(8f)) { stats.ClimbRpc(0.4f + 0.6f * strength); controller.AddShake(0.08f); }
                    }
                    break;
                case Restraint.Cocooned:
                    Prompt = $"KOZADASIN!  {Mathf.CeilToInt(stats.HoldTimeLeft.Value)} sn  ·  Arkadaşların ine gelip E ile yırtmalı";
                    break;
            }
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
            bool eng = stats.Role.Value == PlayerRole.Muhendis;
            int wood = GameManager.Discounted(recipe?.wood ?? 0, eng);
            int stone = GameManager.Discounted(recipe?.stone ?? 0, eng);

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
                     (afford ? " | Sol tık: kur, R: döndür, Q: iptal" : " | Yetersiz kaynak, Q: iptal");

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
            int work = stats.Role.Value == PlayerRole.Muhendis ? 2 : 1;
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
