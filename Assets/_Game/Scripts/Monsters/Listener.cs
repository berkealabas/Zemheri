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
        public float wanderSpeed = 1.5f;
        public float investigateSpeed = 4.2f;
        public float lungeSpeed = 9.5f;
        public float lungeDistance = 14f;
        public float killRange = 1.5f;
        public float touchRange = 0.9f;
        public float wanderRadius = 28f;

        enum State { Wander, Investigate, Lunge, Sniff, Rest }
        State state;
        Vector3 goal;
        float stateTime;
        float lastHeardTime;
        float nextListen;
        float nextGrowl;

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

        float NightMult => GameManager.Instance != null && GameManager.Instance.IsNight ? 1.25f : 1f;

        void Update()
        {
            if (!IsServer) return;
            stateTime += Time.deltaTime;

            if (state != State.Rest && Time.time >= nextListen)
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
                    if (MoveTowards(goal, investigateSpeed * NightMult, 1.2f)) { state = State.Sniff; stateTime = 0f; }
                    if (stateTime > 15f) PickWander();
                    break;

                case State.Lunge:
                    if (MoveTowards(goal, lungeSpeed * NightMult, 0.6f) || stateTime > 3f)
                    {
                        Lunging.Value = false;
                        state = State.Sniff; stateTime = 0f;
                    }
                    break;

                case State.Sniff:
                    SetGait(0f);
                    transform.Rotate(0f, 60f * Time.deltaTime, 0f);
                    if (stateTime > 3f) PickWander();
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
                if (p == null || !p.IsAlive || p.Hold.Value == Restraint.Carried || p.Hold.Value == Restraint.Cocooned) continue;
                float d = Flat(p.transform.position - transform.position).magnitude;
                bool hunting = state == State.Lunge || state == State.Investigate;
                if (d <= touchRange || (hunting && d <= killRange))
                {
                    Kill(p);
                    break;
                }
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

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
                float score = r - d;
                if (score > bestScore) { bestScore = score; bestPos = p.transform.position; heard = true; }
            }

            // Anlık sesler (kapan, çığlık, balta, çan)
            foreach (var s in NoiseEvents.Recent)
            {
                if (s.time <= lastHeardTime) continue;
                float d = Flat(s.position - transform.position).magnitude;
                if (d > s.radius) continue;
                float score = s.radius - d + 5f;
                if (score > bestScore) { bestScore = score; bestPos = s.position; heard = true; }
            }
            lastHeardTime = Time.time;
            if (!heard) return;

            goal = bestPos;
            float dist = Flat(bestPos - transform.position).magnitude;
            if (dist <= lungeDistance)
            {
                if (state != State.Lunge) SoundRpc("shriek", 0.9f);
                state = State.Lunge;
                Lunging.Value = true;
            }
            else if (state != State.Lunge)
            {
                if (state != State.Investigate) SoundRpc("growl", 0.8f);
                state = State.Investigate;
            }
            stateTime = 0f;
        }

        void Kill(PlayerStats p)
        {
            p.Damage(9999f);
            p.ToastFromServer("Dinleyen seni duydu!");
            SoundRpc("growl", 1f);
            Lunging.Value = false;
            state = State.Rest;
            stateTime = 0f;
        }

        public override void ServerHit(PlayerStats attacker)
        {
            // Vurmak çok gürültülü: hemen döner
            if (attacker != null) { goal = attacker.transform.position; state = State.Lunge; Lunging.Value = true; stateTime = 0f; SoundRpc("shriek", 1f); }
        }
    }
}
