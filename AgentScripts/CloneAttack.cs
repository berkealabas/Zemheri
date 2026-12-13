// Klon oyuncuda çalışır: Taşıyıcı'nın yanına gidip 3 kez vurur.
using ForestSurvival; using UnityEngine; using System.Linq;
UnityEditor.EditorApplication.isPaused = false;
var nm = Unity.Netcode.NetworkManager.Singleton;
var me = nm.LocalClient.PlayerObject;
var car = Monster.All.OfType<Carrier>().First();
var pi = me.GetComponent<PlayerInteraction>();
var atk = typeof(PlayerInteraction).GetMethod("AttackRpc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
string r = "";
for (int i = 0; i < 3; i++)
{
    var t = Terrain.activeTerrain;
    var p = car.transform.position + car.transform.forward * 1.6f; p.y = t.SampleHeight(p) + t.transform.position.y + 0.05f;
    me.GetComponent<PlayerController>().Teleport(p);
    await System.Threading.Tasks.Task.Delay(350);
    atk.Invoke(pi, new object[] { new Unity.Netcode.NetworkObjectReference(car.NetworkObject) });
    await System.Threading.Tasks.Task.Delay(400);
    r += $"hit{i + 1} hits={car.Hits.Value} carrying={car.CarryingClient.Value} ";
}
return r;
