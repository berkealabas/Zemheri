// Klon oyuncuda çalışır: kapandaki/kozadaki arkadaşın yanına gidip E basılı tutar gibi kurtarma isteği yollar.
using ForestSurvival; using UnityEngine; using System.Linq;
UnityEditor.EditorApplication.isPaused = false;
var nm = Unity.Netcode.NetworkManager.Singleton;
var me = nm.LocalClient.PlayerObject;
var target = PlayerStats.All.First(p => p.OwnerClientId != nm.LocalClientId);
var t = Terrain.activeTerrain;
var pos = target.transform.position + new Vector3(1.4f, 0, 0); pos.y = t.SampleHeight(pos) + t.transform.position.y + 0.05f;
me.GetComponent<PlayerController>().Teleport(pos);
await System.Threading.Tasks.Task.Delay(600);
var pi = me.GetComponent<PlayerInteraction>();
var tick = typeof(PlayerInteraction).GetMethod("RescueTickRpc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
int n = 0;
for (int i = 0; i < 50 && target.Hold.Value != Restraint.None; i++)
{
    tick.Invoke(pi, new object[] { new Unity.Netcode.NetworkObjectReference(target.NetworkObject), default(Unity.Netcode.RpcParams) });
    n++;
    await System.Threading.Tasks.Task.Delay(100);
}
return $"ticks {n} target hold {target.Hold.Value} progress {target.ReleaseProgress.Value:F2}";
