using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Takımın ortak deposu. Sadece sunucu değiştirir.</summary>
    public class TeamInventory : NetworkBehaviour
    {
        public static TeamInventory Instance { get; private set; }

        [SerializeField] int startWood = 0;
        [SerializeField] int startStone = 0;
        [SerializeField] int startFood = 4;
        [SerializeField] int startWater = 4;

        public NetworkVariable<int> Wood = new(0);
        public NetworkVariable<int> Stone = new(0);
        public NetworkVariable<int> Food = new(0);
        public NetworkVariable<int> Water = new(0);

        int[] snapshot = new int[4];

        void Awake() => Instance = this;

        public override void OnNetworkSpawn()
        {
            if (IsServer) ResetToStart();
        }

        public void ResetToStart()
        {
            Wood.Value = startWood;
            Stone.Value = startStone;
            Food.Value = startFood;
            Water.Value = startWater;
        }

        NetworkVariable<int> Var(ResourceType t) => t switch
        {
            ResourceType.Wood => Wood,
            ResourceType.Stone => Stone,
            ResourceType.Food => Food,
            _ => Water
        };

        public int Get(ResourceType t) => Var(t).Value;

        public void Add(ResourceType t, int amount)
        {
            if (!IsServer) return;
            Var(t).Value = Mathf.Max(0, Var(t).Value + amount);
        }

        public bool Has(int wood, int stone)
            => Wood.Value >= wood && Stone.Value >= stone;

        public bool TrySpend(int wood, int stone)
        {
            if (!IsServer || !Has(wood, stone)) return false;
            Wood.Value -= wood;
            Stone.Value -= stone;
            return true;
        }

        public bool TryTake(ResourceType t, int amount)
        {
            if (!IsServer || Var(t).Value < amount) return false;
            Var(t).Value -= amount;
            return true;
        }

        public void TakeSnapshot()
        {
            snapshot[0] = Wood.Value;
            snapshot[1] = Stone.Value;
            snapshot[2] = Food.Value;
            snapshot[3] = Water.Value;
        }

        public void RestoreSnapshot()
        {
            Wood.Value = snapshot[0];
            Stone.Value = snapshot[1];
            Food.Value = snapshot[2];
            Water.Value = snapshot[3];
        }
    }
}
