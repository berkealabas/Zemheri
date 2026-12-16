using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    [System.Serializable]
    public class BuildRecipe
    {
        public StructureType type;
        public NetworkObject prefab;
        public int wood;
        public int stone;
    }

    /// <summary>
    /// Gün döngüsünü, kuralları, görevleri, başarı/başarısızlığı ve istatistikleri yönetir.
    /// Bütün kararlar sunucuda verilir; istemciler NetworkVariable'ları okur.
    /// </summary>
    public class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Günler")]
        public DayRule[] rules;
        public float dayDuration = 240f;
        public float nightDuration = 90f;
        public float resultDuration = 6f;

        [Header("Oyuncular")]
        public Transform[] spawnPoints;

        [Header("İnşa")]
        public BuildRecipe[] recipes;
        public float maxBuildDistance = 7f;

        [Header("Yaratık")]
        public NetworkObject creaturePrefab;

        [Header("Kaçış turu")]
        public NetworkObject bearTrapPrefab;
        public NetworkObject snarePrefab;
        public NetworkObject pitPrefab;
        public NetworkObject listenerPrefab;
        public NetworkObject carrierPrefab;
        public NetworkObject scavengerPrefab;
        public NetworkObject[] partPrefabs;
        [Tooltip("Ölen oyuncunun ruhu: kamyona getirilince oyuncu dirilir")] public NetworkObject soulPrefab;
        [Tooltip("Tuzak ve parçaların kampa/kamyona en az uzaklığı")] public float safeRadius = 16f;
        public float runAreaRadius = 100f;
        public float truckEscapeRadius = 7f;

        [Header("Kütükler")]
        public NetworkObject smallLogPrefab;
        public NetworkObject bigLogPrefab;
        public float treeCrushLength = 7f;
        public float treeCrushDamage = 30f;

        public NetworkVariable<int> DayIndex = new(0);
        public NetworkVariable<DayPhase> Phase = new(DayPhase.Lobby);
        public NetworkVariable<float> PhaseTimeLeft = new(0f);
        public NetworkVariable<int> QuestProgress = new(0);
        public NetworkVariable<int> QuestGoal = new(0);
        public NetworkVariable<bool> LastResultSuccess = new(false);
        public NetworkVariable<FixedString128Bytes> LastResultReason = new();

        public NetworkVariable<int> StatDeaths = new(0);
        public NetworkVariable<int> StatDowns = new(0);
        public NetworkVariable<int> StatRevives = new(0);
        public NetworkVariable<int> StatRetries = new(0);
        public NetworkVariable<int> StatGathered = new(0);
        public NetworkVariable<int> StatBuilt = new(0);
        public NetworkVariable<float> StatTotalTime = new(0f);
        public NetworkVariable<int> StatTrapped = new(0);
        public NetworkVariable<int> StatCarried = new(0);
        public NetworkVariable<int> StatCocooned = new(0);
        public NetworkVariable<int> StatRescues = new(0);
        public NetworkVariable<int> StatSouls = new(0);

        [Header("Kampta toplanma")]
        public float campRadius = 9f;
        public float campReadySeconds = 5f;
        /// <summary>0'dan büyükse herkes kampta: gece bu kadar saniye sonra başlar.</summary>
        public NetworkVariable<float> CampCountdown = new(-1f);
        // Kaçış turu görev zinciri
        public NetworkVariable<bool> CabinUnlocked = new(false);
        public NetworkVariable<bool> GasSiphoned = new(false);
        /// <summary>Kamyon motorunun ısınmasına kalan süre. -1: henüz çalıştırılmadı, 0: hazır.</summary>
        public NetworkVariable<float> EngineWarmLeft = new(-1f);
        public NetworkObject keyPrefab;
        // Gecenin musallatı (folklor yaratığı) ve takımın tahmini
        public NetworkVariable<Haunt> CurrentHaunt = new(Haunt.Gulyabani);
        public NetworkVariable<byte> TeamGuess = new(HauntInfo.NoGuess);
        // Kampanya: 5 gece, zorluk
        public NetworkVariable<int> Night = new(0);            // 0..4
        public NetworkVariable<byte> Difficulty = new(1);       // 0 Kolay · 1 Normal · 2 Zor · 3 Kâbus
        static readonly float[] DiffCount = { 0.7f, 1f, 1.2f, 1.4f };
        static readonly float[] DiffSpeed = { 0.85f, 1f, 1.1f, 1.2f };
        static readonly float[] DiffTime = { 1.4f, 1f, 0.85f, 0.7f };
        public float MonsterSpeedMul => DiffSpeed[Mathf.Clamp(Difficulty.Value, 0, 3)] * (1f + 0.04f * Night.Value);
        public float TimeMul => DiffTime[Mathf.Clamp(Difficulty.Value, 0, 3)];
        public float CountMul => DiffCount[Mathf.Clamp(Difficulty.Value, 0, 3)];
        public NetworkObject albastiPrefab;
        public NetworkObject karakoncolosPrefab;
        [Tooltip("Takım yaratığı doğru tahmin ettiyse motor bu kadar sürede ısınır")] public float engineWarmSecondsCorrect = 15f;
        public bool GuessCorrect => TeamGuess.Value != HauntInfo.NoGuess && TeamGuess.Value == (byte)CurrentHaunt.Value;
        public float engineWarmSeconds = 30f;
        float engineNoiseTimer, engineAlertTimer;

        public DayRule CurrentRule =>
            rules != null && DayIndex.Value >= 0 && DayIndex.Value < rules.Length ? rules[DayIndex.Value] : null;

        public bool IsRun => CurrentRule != null && CurrentRule.questType == QuestType.RepairTruck;
        float DayLength => CurrentRule != null && CurrentRule.dayDurationOverride > 0f ? CurrentRule.dayDurationOverride : dayDuration;
        float NightLength => CurrentRule != null && CurrentRule.nightDurationOverride > 0f ? CurrentRule.nightDurationOverride : nightDuration;

        public bool IsPlaying => Phase.Value == DayPhase.Day || Phase.Value == DayPhase.Night;
        public bool IsNight => Phase.Value == DayPhase.Night;

        // Sunucu tarafı gün içi sayaçlar
        readonly Dictionary<ulong, int> drinksToday = new();
        readonly HashSet<ulong> structuresAtDayStart = new();
        readonly HashSet<ulong> logsAtDayStart = new();
        readonly Dictionary<ulong, float> noisyTime = new();
        float acidTimer;
        float allDownTimer;
        int foodToday;
        int totalToday;

        void Awake() => Instance = this;

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        // ---------- Akış ----------

        /// <summary>Sunucu: lobiden ilk güne geçer.</summary>
        public void StartGame() => StartCampaign(1, GameSettings.Difficulty);

        /// <summary>Host lobiden başlatır: hangi geceden ve hangi zorlukta.</summary>
        public void StartCampaign(int startNight, int difficulty)
        {
            if (!IsServer || Phase.Value != DayPhase.Lobby) return;
            Night.Value = Mathf.Clamp(startNight - 1, 0, Story.Nights - 1);
            Difficulty.Value = (byte)Mathf.Clamp(difficulty, 0, 3);
            StatDeaths.Value = StatDowns.Value = StatRevives.Value = StatRetries.Value = 0;
            StatGathered.Value = StatBuilt.Value = 0;
            StatTotalTime.Value = 0;
            StatTrapped.Value = StatCarried.Value = StatCocooned.Value = StatRescues.Value = StatSouls.Value = 0;
            DayIndex.Value = 0;
            TeamInventory.Instance.ResetToStart();
            BeginDay(false);
        }

        void BeginDay(bool retry)
        {
            if (retry)
            {
                StatRetries.Value++;
                RestoreWorld();
            }
            else
            {
                SnapshotWorld();
            }

            drinksToday.Clear();
            noisyTime.Clear();
            foodToday = 0;
            totalToday = 0;
            DespawnCreatures();

            var spawns = spawnPoints;
            int i = 0;
            foreach (var p in PlayerStats.All)
            {
                var pos = spawns != null && spawns.Length > 0
                    ? spawns[i % spawns.Length].position
                    : new Vector3(i * 2f, 1f, 0f);
                p.ServerResetForNewDay(pos);
                i++;
            }

            if (IsRun) SetupRun();

            Phase.Value = DayPhase.Day;
            PhaseTimeLeft.Value = DayLength;
            CampCountdown.Value = -1f;
            UpdateQuest();

            // Gün başlangıcı artık her istemcide büyük giriş kartıyla gösteriliyor (GameHUD).
        }

        void Update()
        {
            if (!IsServer) return;
            if (Phase.Value != DayPhase.Lobby) TickWoodPile();

            // F8 (kurucu, test): lobide tüm geceleri açar; gecede o geceyi başarıyla geçer
            if (GameInput.DebugSkipDown())
            {
                if (Phase.Value == DayPhase.Lobby) { GameSettings.UnlockedNight = Story.Nights; GameSettings.Save(); }
                else if (IsPlaying && IsRun) Succeed("Test: gece atlandı.");
                else if (IsPlaying) PhaseTimeLeft.Value = 0.01f;
            }

            switch (Phase.Value)
            {
                case DayPhase.Day:
                case DayPhase.Night:
                    TickPlaying(Time.deltaTime);
                    break;
                case DayPhase.Result:
                    PhaseTimeLeft.Value -= Time.deltaTime;
                    if (PhaseTimeLeft.Value <= 0f) AfterResult();
                    break;
            }
        }

        /// <summary>
        /// Final: iki parça takılınca motor çalışır ve ısınması süre ister. Motor çok gürültülü:
        /// bütün canavarlar kamyona koşar. Isınma bitince herkes kamyona toplanıp kaçar.
        /// </summary>
        void TickEngine(float dt)
        {
            var truck = Truck.Instance;
            if (truck == null) return;
            if (EngineWarmLeft.Value < 0f)
            {
                if (truck.Complete)
                {
                    EngineWarmLeft.Value = (GuessCorrect ? engineWarmSecondsCorrect + Night.Value * 2f : engineWarmSeconds + Night.Value * 3f) / TimeMul;
                    if (GuessCorrect) AnnounceRpc($"Yaratığı doğru bildiniz ({HauntInfo.Name(CurrentHaunt.Value)}): ona göre hazırlandınız, motor hızlı ısınacak!");
                    engineNoiseTimer = 0f; engineAlertTimer = 0f;
                    AnnounceRpc($"Motor çalıştı ama ısınması lazım! {Mathf.RoundToInt(engineWarmSeconds)} saniye dayanın — gürültü her şeyi buraya çekiyor!");
                }
                return;
            }
            if (EngineWarmLeft.Value <= 0f) return;
            EngineWarmLeft.Value = Mathf.Max(0f, EngineWarmLeft.Value - dt);
            engineNoiseTimer -= dt; engineAlertTimer -= dt;
            if (engineNoiseTimer <= 0f)
            {
                engineNoiseTimer = 1.5f;
                NoiseEvents.Emit(truck.transform.position, 160f, null);
                truck.EngineFxRpc();
            }
            if (engineAlertTimer <= 0f)
            {
                engineAlertTimer = 4f;
                foreach (var m in Monster.All)
                    if (m is Carrier c) c.ServerAlert(truck.transform.position);
            }
            if (EngineWarmLeft.Value <= 0f) AnnounceRpc("Motor ısındı! Hepiniz kamyona — KAÇIN!");
        }

        public string HauntReveal()
        {
            string truth = HauntInfo.Name(CurrentHaunt.Value);
            if (TeamGuess.Value == HauntInfo.NoGuess) return $"Bu geceki yaratık: {truth}. (Tahmin etmediniz)";
            return GuessCorrect ? $"Bu geceki yaratık: {truth}. Doğru bildiniz!"
                                : $"Bu geceki yaratık: {truth}. Siz {HauntInfo.Name((Haunt)TeamGuess.Value)} sandınız.";
        }

        /// <summary>Sunucu: bir oyuncu günlükten takımın tahminini seçti.</summary>
        public void ServerSetGuess(byte guess, string who)
        {
            if (!IsServer || !IsRun || !IsPlaying) return;
            if (guess != HauntInfo.NoGuess && guess > (byte)Haunt.Karakoncolos) return;
            if (EngineWarmLeft.Value >= 0f) return; // motor çalıştıktan sonra değiştirilemez
            TeamGuess.Value = guess;
            AnnounceRpc(guess == HauntInfo.NoGuess ? $"{who} tahmini sildi." : $"{who} tahmin etti: {HauntInfo.Name((Haunt)guess)}");
        }

        /// <summary>Kaçış turu görev listesi (HUD için).</summary>
        public string RunObjectives()
        {
            var truck = Truck.Instance;
            bool hasCabin = Landmark.Find(LandmarkKind.Cabin) != null, hasCar = Landmark.Find(LandmarkKind.Car) != null;
            bool battery = truck != null && (truck.Installed.Value & 1) != 0;
            bool gas = truck != null && (truck.Installed.Value & 2) != 0;
            var sb = new System.Text.StringBuilder();
            void Line(bool done, string t) => sb.Append(done ? "[X] " : "[  ] ").Append(t).Append('\n');
            if (hasCabin)
            {
                Line(CabinUnlocked.Value, "Anahtarı bul, avcı kulübesine götür");
                Line(battery, "Kulübedeki aküyü kamyona tak (2 kişi)");
            }
            else Line(battery, "Aküyü bul, kamyona tak");
            Line(gas, hasCar ? "Kaza yapan arabadan benzin çek, kamyona dök" : "Benzini bul, kamyona dök");
            if (EngineWarmLeft.Value > 0f) Line(false, $"Motor ısınıyor: {Mathf.CeilToInt(EngineWarmLeft.Value)} sn DAYANIN!");
            else if (EngineWarmLeft.Value == 0f) Line(false, "Hepiniz kamyona — kaçın!");
            else Line(false, "Kamyonu çalıştır ve kaç");
            Line(TeamGuess.Value != HauntInfo.NoGuess, TeamGuess.Value == HauntInfo.NoGuess
                ? "Yaratığı tahmin et (J: günlük) · doğruysa motor 2 kat hızlı ısınır"
                : $"Tahmininiz: {HauntInfo.Name((Haunt)TeamGuess.Value)} (J ile değiştir)");
            return sb.ToString().TrimEnd();
        }

        /// <summary>Sunucu: oyuncu arabadan benzini çekti.</summary>
        public void ServerSiphon(PlayerStats p)
        {
            if (!IsServer || !IsRun || GasSiphoned.Value || p == null || !p.IsAlive) return;
            var car = Landmark.Find(LandmarkKind.Car);
            if (car == null || Vector3.Distance(p.transform.position, car.transform.position) > 6f) return;
            if (partPrefabs == null) return;
            foreach (var pf in partPrefabs)
            {
                if (pf == null || pf.GetComponent<Log>()?.partName != "Benzin") continue;
                var pos = car.spot != null ? car.spot.position : car.transform.position + car.transform.right * 2f;
                pos.y = Ground(pos) + 0.6f;
                Instantiate(pf, pos, Quaternion.identity).Spawn(true);
                GasSiphoned.Value = true;
                AnnounceRpc($"{p.DisplayName} benzini çekti! Bidonu kamyona götürün.");
                return;
            }
        }

        void TickPlaying(float dt)
        {
            StatTotalTime.Value += dt;
            if (!IsRun) PhaseTimeLeft.Value -= dt; // kaçış turunda süre sınırı yok
            UpdateQuest();
            TickNoise(dt);

            if (IsRun) TickEngine(dt);
            if (IsRun)
            {
                // Biri ölünce tur bitmez: ruhu kamyona götürülürse dirilir. Herkes ölürse tur biter.
                // Ayakta (kendi başına bir şey yapabilen) kimse kalmadıysa: kısa bir bekleyişten sonra tur yeniden başlar
                bool anyoneUp = false;
                foreach (var p in PlayerStats.All)
                    if (p.State.Value == PlayerState.Alive && p.Hold.Value != Restraint.Carried && p.Hold.Value != Restraint.Cocooned) { anyoneUp = true; break; }
                if (!anyoneUp && PlayerStats.All.Count > 0)
                {
                    allDownTimer += dt;
                    if (allDownTimer > 3f) { allDownTimer = 0f; Fail("Herkes düştü. Orman sizi yuttu.  " + HauntReveal()); return; }
                }
                else allDownTimer = 0f;
            }
            else
            {
                foreach (var p in PlayerStats.All)
                {
                    if (p.State.Value == PlayerState.Dead)
                    {
                        Fail($"{p.DisplayName} öldü.");
                        return;
                    }
                }
            }

            TickCampReady(dt);
            TickAcidDamage(dt);

            if (PhaseTimeLeft.Value > 0f) return;

            var r = CurrentRule;
            bool done = IsQuestComplete();

            if (Phase.Value == DayPhase.Day)
            {
                if (r != null && r.deadline == QuestDeadline.NightStart && !done)
                {
                    Fail("Görev gece başlamadan tamamlanmadı.");
                    return;
                }
                Phase.Value = DayPhase.Night;
                PhaseTimeLeft.Value = NightLength;
                AnnounceRpc("Gece başladı.");
            }
            else
            {
                if (IsRun) Fail("Gece bitti, kamyon çalıştırılamadı. Orman sizi yuttu.");
                else if (!done) Fail("Görev gün bitmeden tamamlanmadı.");
                else Succeed();
            }
        }

        /// <summary>Asit yağmuru gecesi: belirli aralıklarla rastgele bir çatı erir, oyuncular onarmalı.</summary>
        void TickAcidDamage(float dt)
        {
            var r = CurrentRule;
            if (r == null || !r.nightAcidRain || !IsNight) { acidTimer = 0f; return; }
            acidTimer += dt;
            // Oyuncu sayısı arttıkça daha sık erir
            float interval = Mathf.Lerp(9f, 4f, Mathf.InverseLerp(1, 6, PlayerStats.All.Count));
            if (acidTimer < interval) return;
            acidTimer = 0f;
            var roofs = Structure.All.FindAll(s => s.type == StructureType.Roof && s.Work.Value > 0);
            if (roofs.Count == 0) return;
            roofs[Random.Range(0, roofs.Count)].ServerDamage(2);
        }

        /// <summary>Gündüz görevi bittiyse ve herkes kamp ateşinin başındaysa geri sayımla geceye geç.</summary>
        void TickCampReady(float dt)
        {
            bool ready = (Phase.Value == DayPhase.Day || (IsRun && Phase.Value == DayPhase.Night)) && IsQuestComplete() && PlayerStats.All.Count > 0
                         && (!IsRun || EngineWarmLeft.Value == 0f);
            if (ready)
            {
                int alive = 0;
                foreach (var p in PlayerStats.All)
                {
                    if (IsRun && p.State.Value == PlayerState.Dead) continue; // ölüler beklenmez (ruhlarını getirmek size kalmış)
                    var flat = p.transform.position - EscapeCenter; flat.y = 0f;
                    if (p.State.Value != PlayerState.Alive || p.Hold.Value != Restraint.None || flat.magnitude > EscapeRadius) { ready = false; break; }
                    alive++;
                }
                if (alive == 0) ready = false;
            }

            if (!ready) { if (CampCountdown.Value >= 0f) CampCountdown.Value = -1f; return; }

            if (CampCountdown.Value < 0f) CampCountdown.Value = campReadySeconds;
            CampCountdown.Value = Mathf.Max(0f, CampCountdown.Value - dt);
            if (CampCountdown.Value <= 0f)
            {
                CampCountdown.Value = -1f;
                if (IsRun) Succeed(Story.Endings[Mathf.Clamp(Night.Value, 0, Story.Nights - 1)] + "  " + HauntReveal());
                else PhaseTimeLeft.Value = 0.01f;
            }
        }

        public Vector3 EscapeCenter => IsRun && Truck.Instance != null ? Truck.Instance.transform.position : Vector3.zero;
        float EscapeRadius => IsRun ? truckEscapeRadius : campRadius;

        void Succeed(string reason = "Gün başarıyla tamamlandı!")
        {
            LastResultSuccess.Value = true;
            LastResultReason.Value = reason;
            Phase.Value = DayPhase.Result;
            PhaseTimeLeft.Value = resultDuration;
            DespawnCreatures();
        }

        void Fail(string reason)
        {
            LastResultSuccess.Value = false;
            LastResultReason.Value = reason;
            Phase.Value = DayPhase.Result;
            PhaseTimeLeft.Value = resultDuration;
            DespawnCreatures();
        }

        void AfterResult()
        {
            if (!LastResultSuccess.Value)
            {
                BeginDay(true);
                return;
            }

            if (IsRun)
            {
                GameSettings.NightCleared(Night.Value + 1); // host'un ilerlemesi kaydedilir
                if (Night.Value + 1 < Story.Nights) { Night.Value++; BeginDay(false); return; }
                Phase.Value = DayPhase.Victory;
                PhaseTimeLeft.Value = 0;
                AnnounceRpc("Zemheri'yi atlattınız!");
                return;
            }
            if (DayIndex.Value + 1 >= rules.Length)
            {
                Phase.Value = DayPhase.Victory;
                PhaseTimeLeft.Value = 0;
                AnnounceRpc(IsRun ? "Ormandan kaçtınız!" : "Helikopter geldi! Hepiniz kurtuldunuz.");
                return;
            }

            DayIndex.Value++;
            BeginDay(false);
        }

        // ---------- Görev ----------

        void UpdateQuest()
        {
            var r = CurrentRule;
            if (r == null) { QuestProgress.Value = 0; QuestGoal.Value = 0; return; }

            switch (r.questType)
            {
                case QuestType.BuildStructures:
                    QuestGoal.Value = r.questTarget;
                    QuestProgress.Value = Structure.Count(r.questStructure);
                    break;
                case QuestType.DrinkWaterPerPlayer:
                    QuestGoal.Value = PlayerStats.All.Count;
                    int ok = 0;
                    foreach (var p in PlayerStats.All)
                        if (drinksToday.TryGetValue(p.OwnerClientId, out var d) && d >= r.questTarget) ok++;
                    QuestProgress.Value = ok;
                    break;
                case QuestType.GatherFood:
                    QuestGoal.Value = r.questTarget;
                    QuestProgress.Value = foodToday;
                    break;
                case QuestType.GatherTotal:
                    QuestGoal.Value = r.questTarget;
                    QuestProgress.Value = totalToday;
                    break;
                case QuestType.RepairTruck:
                    var truck = Truck.Instance;
                    QuestGoal.Value = truck != null ? truck.requiredParts.Length : 1;
                    QuestProgress.Value = truck != null ? truck.InstalledCount : 0;
                    break;
            }
        }

        public bool IsQuestComplete() => QuestGoal.Value > 0 && QuestProgress.Value >= QuestGoal.Value;

        // ---------- Sunucuya gelen olaylar ----------

        public void ReportGathered(ResourceType t, int amount)
        {
            if (!IsServer) return;
            StatGathered.Value += amount;
            totalToday += amount;
            if (t == ResourceType.Food) foodToday += amount;
        }

        public void ReportDrink(ulong clientId)
        {
            if (!IsServer) return;
            drinksToday.TryGetValue(clientId, out var d);
            drinksToday[clientId] = d + 1;
        }

        public int DrinksToday(ulong clientId) =>
            drinksToday.TryGetValue(clientId, out var d) ? d : 0;

        public void ReportDowned() { if (IsServer) StatDowns.Value++; }

        /// <summary>Sunucu: kaçış turu istatistikleri (trap, carried, cocoon, rescue, soul).</summary>
        public void ReportStat(string what)
        {
            if (!IsServer) return;
            switch (what)
            {
                case "trap": StatTrapped.Value++; break;
                case "carried": StatCarried.Value++; break;
                case "cocoon": StatCocooned.Value++; break;
                case "rescue": StatRescues.Value++; break;
                case "soul": StatSouls.Value++; break;
            }
        }
        public void ReportRevived() { if (IsServer) StatRevives.Value++; }
        public void ReportDied() { if (IsServer) StatDeaths.Value++; }

        // ---------- İnşa ----------

        public BuildRecipe Recipe(StructureType t)
        {
            if (recipes == null) return null;
            foreach (var r in recipes) if (r.type == t) return r;
            return null;
        }

        /// <summary>Sunucu: inşa isteğini doğrular ve yapıyı oluşturur. Hata mesajı ya da null döner.</summary>
        public string TryBuild(PlayerStats builder, StructureType t, Vector3 pos, float yaw)
        {
            if (!IsServer) return "Sunucu değil.";
            if (!IsPlaying) return "Şu an inşa edilemez.";
            if (builder == null || builder.State.Value != PlayerState.Alive) return "Yerdeyken inşa edemezsin.";

            var recipe = Recipe(t);
            if (recipe == null || recipe.prefab == null) return "Bu yapı tanımlı değil.";

            var flat = builder.transform.position; flat.y = pos.y;
            if (Vector3.Distance(flat, pos) > maxBuildDistance) return "Çok uzak.";

            int wood = recipe.wood;
            int stone = recipe.stone;
            if (!TeamInventory.Instance.TrySpend(wood, stone))
                return $"Yetersiz kaynak: {wood} odun, {stone} taş gerekiyor.";

            var no = Instantiate(recipe.prefab, pos, Quaternion.Euler(0, yaw, 0));
            no.Spawn(true);
            StatBuilt.Value++;
            return null;
        }

        // ---------- Gürültü ve yaratık ----------

        void TickNoise(float dt)
        {
            var r = CurrentRule;
            if (r == null || r.noiseThreshold <= 0f || creaturePrefab == null) return;

            foreach (var p in PlayerStats.All)
            {
                if (p.State.Value != PlayerState.Alive) continue;
                var ctrl = p.GetComponent<PlayerController>();
                float noise = ctrl != null ? ctrl.Noise.Value : 0f;

                noisyTime.TryGetValue(p.OwnerClientId, out var t);
                t = noise > r.noiseThreshold ? t + dt : Mathf.Max(0, t - dt);
                noisyTime[p.OwnerClientId] = t;

                if (t >= 0.75f && !NoiseCreature.IsHunting(p))
                {
                    noisyTime[p.OwnerClientId] = 0;
                    var dir = Random.insideUnitCircle.normalized * 16f;
                    var pos = p.transform.position + new Vector3(dir.x, 0, dir.y);
                    var c = Instantiate(creaturePrefab, pos, Quaternion.identity);
                    c.GetComponent<NoiseCreature>().target = p;
                    c.Spawn(true);
                    p.ToastFromServer("Bir şey seni duydu! Sessiz ol ve uzaklaş.");
                }
            }
        }

        void DespawnCreatures()
        {
            for (int i = Monster.All.Count - 1; i >= 0; i--)
            {
                var m = Monster.All[i];
                if (m != null && m.IsSpawned) m.NetworkObject.Despawn(true);
            }
            for (int i = NoiseCreature.All.Count - 1; i >= 0; i--)
            {
                var c = NoiseCreature.All[i];
                if (c != null && c.IsSpawned) c.NetworkObject.Despawn(true);
            }
        }

        // ---------- Kaçış turu ----------

        /// <summary>Sunucu: tuzakları, parçaları ve canavarları rastgele yerleştirir. Her denemede yeniden.</summary>
        void SetupRun()
        {
            var r = CurrentRule;
            NoiseEvents.Clear();
            for (int i = BearTrap.All.Count - 1; i >= 0; i--) if (BearTrap.All[i] != null && BearTrap.All[i].IsSpawned) BearTrap.All[i].NetworkObject.Despawn(true);
            for (int i = Log.All.Count - 1; i >= 0; i--) if (Log.All[i] != null && (Log.All[i].IsPart || Log.All[i].IsSoul) && Log.All[i].IsSpawned) Log.All[i].NetworkObject.Despawn(true);
            DespawnCreatures();
            Truck.Instance?.ServerReset();

            int players = Mathf.Max(1, PlayerStats.All.Count);
            var truckPos = Truck.Instance != null ? Truck.Instance.transform.position : new Vector3(9999, 0, 9999);
            CabinUnlocked.Value = false;
            GasSiphoned.Value = false;
            EngineWarmLeft.Value = -1f;
            TeamGuess.Value = HauntInfo.NoGuess;
            foreach (var p in PlayerStats.All) { p.HasIron.Value = false; p.Dread.Value = 0f; }
            CurrentHaunt.Value = HauntInfo.AllHaunts[Random.Range(0, HauntInfo.AllHaunts.Length)];

            // Görev zinciri: akü kilitli kulübede (anahtar ormanda), benzin kaza yapmış arabadan çekilir
            var cabin = Landmark.Find(LandmarkKind.Cabin);
            var car = Landmark.Find(LandmarkKind.Car);
            var used = new List<Vector3>();
            if (partPrefabs != null)
                foreach (var pf in partPrefabs)
                {
                    if (pf == null) continue;
                    string pn = pf.GetComponent<Log>()?.partName;
                    Vector3 pos;
                    if (pn == "Akü" && cabin != null && cabin.spot != null) pos = cabin.spot.position + Vector3.up * 0.3f;
                    else if (pn == "Benzin" && car != null) continue; // arabadan çekilince çıkar
                    else { pos = RandomSpot(used, 55f, runAreaRadius * 0.92f, truckPos, 40f, 30f); pos.y += 0.6f; }
                    var no = Instantiate(pf, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                    no.Spawn(true);
                    used.Add(pos);
                }
            if (cabin != null && keyPrefab != null)
            {
                // Anahtar: kulübeden ve kamptan uzakta, rastgele bir yerde
                Vector3 kp = Vector3.zero;
                for (int k = 0; k < 40; k++)
                {
                    kp = RandomSpot(used, 35f, runAreaRadius * 0.9f, truckPos, 20f, 20f);
                    if (Vector3.Distance(kp, cabin.transform.position) > 40f) break;
                }
                kp.y += 0.4f;
                Instantiate(keyPrefab, kp, Quaternion.Euler(0, Random.Range(0f, 360f), 0)).Spawn(true);
                used.Add(kp);
            }
            if (car != null) used.Add(car.transform.position);

            // Ayı kapanları: parçaların çevresine biraz daha sık
            int traps = Mathf.RoundToInt((r.trapCount + players * 3 + Night.Value * 4) * CountMul);
            var trapSpots = new List<Vector3>();
            for (int i = 0; i < traps && bearTrapPrefab != null; i++)
            {
                Vector3 pos;
                if (i < used.Count * 3 && used.Count > 0)
                {
                    var c = used[i % used.Count];
                    var off = Random.insideUnitCircle.normalized * Random.Range(4f, 12f);
                    pos = c + new Vector3(off.x, 0, off.y);
                    pos.y = Ground(pos);
                }
                else pos = RandomSpot(trapSpots, safeRadius, runAreaRadius, truckPos, safeRadius, 3f);
                // Tür: %55 ayı kapanı, %25 ip tuzağı (ağaç dibinde), %20 çukur
                float roll = Random.value;
                var prefab = bearTrapPrefab;
                if (roll > 0.8f && pitPrefab != null) prefab = pitPrefab;
                else if (roll > 0.55f && snarePrefab != null)
                {
                    prefab = snarePrefab;
                    var tree = NearestTree(pos, 25f);
                    if (tree.HasValue)
                    {
                        var off = Random.insideUnitCircle.normalized * 1.3f;
                        pos = tree.Value + new Vector3(off.x, 0, off.y);
                        pos.y = Ground(pos);
                    }
                }
                trapSpots.Add(pos);
                var no = Instantiate(prefab, pos + Vector3.up * 0.02f, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                no.Spawn(true);
            }

            // Gecenin yaratığı: sadece o musallat olur (kamptan uzakta başlar)
            switch (CurrentHaunt.Value)
            {
                case Haunt.Gulyabani:
                    for (int i = 0; i < 1 + (players >= 3 ? 1 : 0) + (Night.Value >= 3 ? 1 : 0) && listenerPrefab != null; i++)
                    {
                        var pos = RandomSpot(null, 45f, runAreaRadius * 0.9f, truckPos, 25f, 0f);
                        Instantiate(listenerPrefab, pos, Quaternion.identity).Spawn(true);
                    }
                    break;
                case Haunt.Tepegoz:
                    for (int i = 0; i < 1 + (players >= 5 ? 1 : 0) + (Night.Value >= 3 && Difficulty.Value >= 2 ? 1 : 0) && carrierPrefab != null; i++)
                    {
                        var den = Den.All.Count > 0 ? Den.All[i % Den.All.Count].transform.position : Vector3.zero;
                        var pos = den + new Vector3(2f, 0, 2f); pos.y = Ground(pos);
                        Instantiate(carrierPrefab, pos, Quaternion.identity).Spawn(true);
                    }
                    break;
                case Haunt.Albasti:
                    if (albastiPrefab != null)
                    {
                        var pos = RandomSpot(null, 50f, runAreaRadius * 0.9f, truckPos, 25f, 0f);
                        var no = Instantiate(albastiPrefab, pos, Quaternion.identity);
                        no.GetComponent<Albasti>().fillSeconds = 24f / CountMul / (1f + 0.07f * Night.Value);
                        no.Spawn(true);
                    }
                    break;
                case Haunt.Karakoncolos:
                    if (karakoncolosPrefab != null)
                    {
                        var pos = RandomSpot(null, 50f, runAreaRadius * 0.9f, truckPos, 25f, 0f);
                        var no = Instantiate(karakoncolosPrefab, pos, Quaternion.identity);
                        no.GetComponent<Karakoncolos>().callEvery = 38f / CountMul / (1f + 0.08f * Night.Value);
                        no.Spawn(true);
                    }
                    break;
            }
        }

        /// <summary>Sunucu: oyuncu öldü. Kaçış turunda yerinde bir ruh bırakır.</summary>
        /// <summary>Sunucu: ipe asılan / çukura düşen oyuncu için Hortlak çıkar.</summary>
        public void ServerSpawnScavenger(PlayerStats p, float totalTime)
        {
            if (!IsServer || scavengerPrefab == null || p == null || !IsPlaying) return;
            foreach (var m in Monster.All) if (m is Scavenger sc && sc.Target == p) return; // zaten biri geliyor
            var no = Instantiate(scavengerPrefab, p.transform.position, Quaternion.identity);
            no.GetComponent<Scavenger>().ServerInit(p, totalTime);
            no.Spawn(true);
        }

        public void ServerOnPlayerDied(PlayerStats p, Vector3? at = null)
        {
            if (!IsServer || !IsRun || soulPrefab == null || p == null) return;
            var pos = (at ?? p.transform.position) + Vector3.up * 0.8f;
            var no = Instantiate(soulPrefab, pos, Quaternion.identity);
            var log = no.GetComponent<Log>();
            if (log != null) log.SoulOf.Value = p.OwnerClientId;
            no.Spawn(true);
            AnnounceRpc($"{p.DisplayName} öldü! Ruhunu kamyona götürürseniz dirilir.");
        }

        static Vector3? NearestTree(Vector3 p, float maxDist)
        {
            Vector3? best = null; float bd = maxDist;
            foreach (var n in Object.FindObjectsByType<ResourceNode>())
            {
                if (n.yields != ResourceType.Wood || n.IsDepleted) continue;
                var d = n.transform.position - p; d.y = 0;
                if (d.magnitude < bd) { bd = d.magnitude; best = n.transform.position; }
            }
            return best;
        }

        static float Ground(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }

        /// <summary>Kamptan minFromCamp uzakta, maxR içinde, kamyona minFromTruck, diğerlerine minSpacing uzak rastgele bir yer.</summary>
        Vector3 RandomSpot(List<Vector3> others, float minFromCamp, float maxR, Vector3 truckPos, float minFromTruck, float minSpacing)
        {
            Vector3 best = Vector3.zero;
            for (int tries = 0; tries < 60; tries++)
            {
                var c = Random.insideUnitCircle * maxR;
                var p = new Vector3(c.x, 0, c.y);
                if (p.magnitude < minFromCamp) continue;
                var tp = p - truckPos; tp.y = 0;
                if (tp.magnitude < minFromTruck) continue;
                bool ok = true;
                if (others != null) foreach (var o in others) { var d = o - p; d.y = 0; if (d.magnitude < minSpacing) { ok = false; break; } }
                if (!ok) continue;
                // Gölete koyma
                if (Ground(p) < -0.6f) continue;
                best = p;
                break;
            }
            best.y = Ground(best);
            return best;
        }

        // ---------- Kütükler ve devrilen ağaçlar ----------

        /// <summary>Sunucu: ağaç devrildi. Düşüş anında yolundakileri savurur, sonra kütüklere ayrılır.</summary>
        public void ServerFellTree(ResourceNode tree, Vector3 gathererPos)
        {
            if (!IsServer || tree == null) return;
            StartCoroutine(FellRoutine(tree.transform.position, gathererPos));
        }

        System.Collections.IEnumerator FellRoutine(Vector3 basePos, Vector3 gathererPos)
        {
            var dir = basePos - gathererPos; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();

            // Ağacın yere çarpma anı (FxManager'daki devrilme süresiyle aynı)
            yield return new WaitForSeconds(1.05f);

            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive) continue;
                var rel = p.transform.position - basePos; rel.y = 0f;
                float along = Vector3.Dot(rel, dir);
                if (along < 0.6f || along > treeCrushLength) continue;
                var side = rel - dir * along;
                if (side.magnitude > 1.4f) continue;

                p.Damage(treeCrushDamage);
                var push = (side.sqrMagnitude > 0.01f ? side.normalized : Vector3.Cross(Vector3.up, dir)) * 7f + dir * 3f + Vector3.up * 6f;
                p.GetComponent<PlayerController>()?.KnockbackFromServer(push);
                AnnounceRpc($"Ağaç {p.DisplayName} oyuncusunun üstüne devrildi!");
            }

            yield return new WaitForSeconds(0.15f);
            if (Phase.Value == DayPhase.Lobby || Phase.Value == DayPhase.Victory) yield break;

            // Kütükler: gövde boyunca bir büyük, iki küçük
            SpawnLog(bigLogPrefab, basePos + dir * 3.2f, dir);
            SpawnLog(smallLogPrefab, basePos + dir * 1.1f, dir);
            SpawnLog(smallLogPrefab, basePos + dir * 5.6f, dir);
        }

        void SpawnLog(NetworkObject prefab, Vector3 pos, Vector3 dir)
        {
            if (prefab == null) return;
            var t = Terrain.activeTerrain;
            if (t != null) pos.y = t.SampleHeight(pos) + t.transform.position.y + 0.7f;
            else pos.y += 0.7f;
            var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));
            var no = Instantiate(prefab, pos, rot);
            no.Spawn(true);
        }

        void TickWoodPile()
        {
            for (int i = Log.All.Count - 1; i >= 0; i--)
            {
                var log = Log.All[i];
                if (log == null || !log.IsSpawned || log.IsCarried) continue;
                if (log.IsSoul)
                {
                    var truck = Truck.Instance;
                    if (truck != null && truck.InRange(log.transform.position))
                    {
                        foreach (var p in PlayerStats.All)
                            if (p.OwnerClientId == log.SoulOf.Value && p.State.Value == PlayerState.Dead)
                            {
                                var spot = truck.transform.position + truck.transform.right * 3f;
                                spot.y = Ground(spot) + 0.2f;
                                p.ServerRespawn(spot, 50f);
                                StatSouls.Value++;
                                AnnounceRpc($"{p.DisplayName} dirildi!");
                            }
                        log.NetworkObject.Despawn(true);
                    }
                    continue;
                }
                if (log.IsPart && log.partName == "Anahtar")
                {
                    var cab = Landmark.Find(LandmarkKind.Cabin);
                    if (cab != null && cab.doorPoint != null && !CabinUnlocked.Value &&
                        Vector3.Distance(log.transform.position, cab.doorPoint.position) < 3f)
                    {
                        CabinUnlocked.Value = true;
                        AnnounceRpc("Kulübenin kapısı açıldı! Akü içeride.");
                        log.NetworkObject.Despawn(true);
                    }
                    continue;
                }
                if (log.IsPart)
                {
                    var truck = Truck.Instance;
                    if (truck != null && truck.InRange(log.transform.position) && truck.ServerInstall(log.partName))
                        log.NetworkObject.Despawn(true);
                    continue;
                }
                var pile = WoodPile.Near(log.transform.position);
                if (pile == null) continue;
                TeamInventory.Instance.Add(ResourceType.Wood, log.woodValue);
                ReportGathered(ResourceType.Wood, log.woodValue);
                DepositFxRpc(log.transform.position, log.woodValue);
                log.NetworkObject.Despawn(true);
            }
        }

        [Rpc(SendTo.Everyone)]
        void DepositFxRpc(Vector3 pos, int amount)
        {
            FxManager.Emit(FxManager.Burst.WoodChips, pos, 12);
            FxManager.Float(pos + Vector3.up * 0.8f, $"+{amount} Odun", new Color(1f, 0.85f, 0.45f));
            GameAudio.Play("thud", pos, 0.5f, 0.1f);
            GameAudio.Play("pickup", pos, 0.8f);
        }

        // ---------- Dünya anlık görüntüsü ----------

        void SnapshotWorld()
        {
            TeamInventory.Instance.TakeSnapshot();
            foreach (var n in ResourceNode.All) n.Refill();
            foreach (var n in ResourceNode.All) n.TakeSnapshot();
            structuresAtDayStart.Clear();
            foreach (var s in Structure.All) structuresAtDayStart.Add(s.NetworkObjectId);
            logsAtDayStart.Clear();
            foreach (var l in Log.All) logsAtDayStart.Add(l.NetworkObjectId);
        }

        void RestoreWorld()
        {
            TeamInventory.Instance.RestoreSnapshot();
            foreach (var n in ResourceNode.All) n.RestoreSnapshot();
            for (int i = Structure.All.Count - 1; i >= 0; i--)
            {
                var s = Structure.All[i];
                if (!structuresAtDayStart.Contains(s.NetworkObjectId))
                    s.NetworkObject.Despawn(true);
            }
            for (int i = Log.All.Count - 1; i >= 0; i--)
            {
                var l = Log.All[i];
                if (l != null && !logsAtDayStart.Contains(l.NetworkObjectId)) l.NetworkObject.Despawn(true);
            }
        }

        // ---------- Duyurular ----------

        public void AnnounceDowned(string playerName)
        {
            if (IsServer) AnnounceRpc($"{playerName} yere düştü! 60 saniye içinde kaldırın (ibre kırmızıdayken sol tık).");
        }

        public Vector3 SpawnPointFor(int index)
        {
            if (spawnPoints == null || spawnPoints.Length == 0) return new Vector3(index * 2f, 1f, 0f);
            return spawnPoints[index % spawnPoints.Length].position;
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message)
        {
            GameHUD.Toast(message);
        }
    }
}
