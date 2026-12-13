using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// DİNLEYEN: kör. Yavaşça dolaşır, sese gider. Ses yakındaysa çok hızlı atılır;
    /// ulaştığı oyuncuyu anında yere serer. Eğilip yavaş yürüyen oyuncuyu duymaz.
    /// Kapandaki oyuncunun çığlığı onu çeker.
    /// </summary>
    public class Listener : Monster
    {
        public float wanderSpeed = 1.4f;
        [Tooltip("Sese doğru yürüme hızı: oyuncunun yürüyüşünden (4) yavaş, koşudan (7) çok yavaş")]
        public float investigateSpeed = 3.0f;
        [Tooltip("Atılma hızı: koşan oyuncuyla aşağı yukarı aynı, kısa sürer")]
        public float lungeSpeed = 7.5f;
        public float lungeDistance = 9f;
        public float lungeDuration = 1.3f;
        [Tooltip("Atılmadan önce çığlık atıp durduğu süre: kaçmak için fırsat")]
        public float windup = 0.9f;
        public float lungeCooldown = 4f;
        public float killRange = 1.3f;
        [Tooltip("Avdayken bu kadar yakındaki oyuncuyu ses çıkarmasa da yakalar")] public float huntGrab = 2.8f;
        public float touchRange = 1.2f;
        public float wanderRadius = 28f;

        enum State { Wander, Investigate, Windup, Lunge, Sniff, Search, Rest }
        State state;
        Vector3 goal;
        float stateTime;
        float lastHeardTime;
        long lastSeq;
        float nextListen;
        float nextGrowl;
        float nextLungeAllowed;
        Vector3 lastHeardPos;
        int searchLeft;
        float lastHeardAt;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer) PickWander();
        }

        void PickWander()
        {
            var r = Random.insideUnitCircle * wanderRadius;
            goal = home + new Vector3(r.x, 0f, r.y);
            state = State.Wander;
            stateTime = 0f;
            Lunging.Value = false;
        }

        float NightMult => GameManager.Instance != null && GameManager.Instance.IsNight ? 1.2f : 1f;

        void Update()
        {
            if (!IsServer) return;
            stateTime += Time.deltaTime;

            if (state != State.Rest && state != State.Windup && state != State.Lunge && Time.time >= nextListen)
            {
                nextListen = Time.time + 0.15f;
                Listen();
            }

            switch (state)
            {
                case State.Wander:
                    if (MoveTowards(goal, wanderSpeed) || stateTime > 20f) PickWander();
                    if (Time.time > nextGrowl) { nextGrowl = Time.time + Random.Range(8f, 16f); SoundRpc("growl", 0.5f); }
                    break;

                case State.Investigate:
                    if (MoveTowards(goal, investigateSpeed * NightMult, 1.2f) || Time.time - lastHeardAt > 6f) BeginSearch();
                    break;

                case State.Search:
                    // İzini kaybetti: son duyduğu yerin çevresinde birkaç noktayı koklar, sonra vazgeçer
                    if (MoveTowards(goal, 1.8f, 0.8f) || stateTime > 6f)
                    {
                        if (--searchLeft <= 0) { SoundRpc("growl", 0.5f); PickWander(); }
                        else { state = State.Sniff; stateTime = 0f; }
                    }
                    break;

                case State.Windup:
                    SetGait(0f);
                    FaceTowards(goal);
                    if (stateTime >= windup) { state = State.Lunge; stateTime = 0f; }
                    break;

                case State.Lunge:
                    if (MoveTowards(goal, lungeSpeed, 0.6f) || stateTime > lungeDuration)
                    {
                        Lunging.Value = false;
                        nextLungeAllowed = Time.time + lungeCooldown;
                        searchLeft = 3;
                        state = State.Sniff; stateTime = 0f;
                    }
                    break;

                case State.Sniff:
                    SetGait(0f);
                    transform.Rotate(0f, 60f * Time.deltaTime, 0f);
                    if (stateTime > 1.8f)
                    {
                        if (searchLeft > 0) NextSearchPoint();
                        else BeginSearch();
                    }
                    break;

                case State.Rest:
                    SetGait(0f);
                    if (stateTime > 5f)
                    {
                        // Yere serdiği oyuncudan uzaklaş: Taşıyıcı'ya fırsat
                        home = transform.position + transform.forward * -20f;
                        PickWander();
                    }
                    return;
            }

            // Temas: atılırken/araştırırken yakındaki oyuncuyu, her durumda değeni yere serer
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive || p.Hold.Value == Restraint.Carried || p.Hold.Value == Restraint.Cocooned || p.Hold.Value == Restraint.Hanging) continue;
                float d = Flat(p.transform.position - transform.position).magnitude;
                // Avdayken (sese gelmiş, arıyor ya da atılıyor) yakına geldiyse sen dursan da yakalar
                bool hunting = state != State.Wander;
                if (d <= touchRange || (hunting && d <= huntGrab))
                {
                    Kill(p);
                    break;
                }
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void BeginSearch()
        {
            searchLeft = 3;
            NextSearchPoint();
        }

        void NextSearchPoint()
        {
            var r = Random.insideUnitCircle * 6f;
            goal = lastHeardPos + new Vector3(r.x, 0f, r.y);
            state = State.Search;
            stateTime = 0f;
            Lunging.Value = false;
        }

        /// <summary>Arada ağaç/kaya varsa ses boğulur (duyulma mesafesi yarıya iner).</summary>
        bool Occluded(Vector3 target)
        {
            var from = transform.position + Vector3.up * 2.2f;
            var to = target + Vector3.up * 1.0f;
            foreach (var h in Physics.RaycastAll(from, (to - from).normalized, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is TerrainCollider) continue;
                if (h.collider.GetComponentInParent<PlayerStats>() != null || h.collider.GetComponentInParent<Monster>() != null) continue;
                if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
                return true;
            }
            return false;
        }

        void Listen()
        {
            float bestScore = 0f;
            Vector3 bestPos = Vector3.zero;
            bool heard = false;

            // Adımlar (sürekli)
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive || p.Hold.Value == Restraint.Carried || p.Hold.Value == Restraint.Cocooned) continue;
                float r = NoiseEvents.FootstepRadius(p);
                if (r <= 0.5f) continue;
                float d = Flat(p.transform.position - transform.position).magnitude;
                if (d > r) continue;
                if (d > 3f && Occluded(p.transform.position)) { r *= 0.5f; if (d > r) continue; }
                float score = r - d;
                if (score > bestScore) { bestScore = score; bestPos = p.transform.position; heard = true; }
            }

            // Anlık sesler (kapan, çığlık, balta, çan)
            foreach (var s in NoiseEvents.Recent)
            {
                if (s.seq <= lastSeq) continue;
                float d = Flat(s.position - transform.position).magnitude;
                float rad = s.radius;
                if (d > 3f && Occluded(s.position)) rad *= 0.6f;
                if (d > rad) continue;
                float score = s.radius - d + 5f;
                if (score > bestScore) { bestScore = score; bestPos = s.position; heard = true; }
            }
            lastHeardTime = Time.time;
            lastSeq = NoiseEvents.LastSeq;
            if (!heard) return;

            goal = bestPos;
            lastHeardPos = bestPos;
            lastHeardAt = Time.time;
            float dist = Flat(bestPos - transform.position).magnitude;
            if (dist <= lungeDistance && Time.time >= nextLungeAllowed)
            {
                // Önce durup çığlık atar: oyuncunun kaçmak için ~1 saniyesi var
                SoundRpc("shriek", 1f);
                BurstRpc(FxManager.Burst.RingAir, transform.position + Vector3.up * 2.4f, 2);
                state = State.Windup;
                Lunging.Value = true;
            }
            else
            {
                if (state != State.Investigate) SoundRpc("growl", 0.8f);
                state = State.Investigate;
            }
            stateTime = 0f;
        }

        void Kill(PlayerStats p)
        {
            p.Damage(9999f);
            BurstRpc(FxManager.Burst.Blood, p.transform.position + Vector3.up * 1.2f, 25);
            p.ToastFromServer("Dinleyen seni duydu!");
            SoundRpc("growl", 1f);
            Lunging.Value = false;
            state = State.Rest;
            stateTime = 0f;
        }

        public override void ServerHit(PlayerStats attacker)
        {
            // Vurmak çok gürültülü: hemen döner
            if (attacker != null) { goal = attacker.transform.position; state = State.Windup; Lunging.Value = true; stateTime = 0f; SoundRpc("shriek", 1f); }
        }
    }
}
