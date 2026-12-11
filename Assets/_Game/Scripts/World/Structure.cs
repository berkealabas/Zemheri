using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Oyuncuların inşa ettiği yapı: çatı, meşale, su arıtıcı.</summary>
    public class Structure : NetworkBehaviour
    {
        public static readonly List<Structure> All = new();

        public StructureType type;

        public static int Count(StructureType t)
        {
            int n = 0;
            foreach (var s in All) if (s.type == t && s.IsSpawned) n++;
            return n;
        }

        public override void OnNetworkSpawn() => All.Add(this);
        public override void OnNetworkDespawn() => All.Remove(this);
    }
}
