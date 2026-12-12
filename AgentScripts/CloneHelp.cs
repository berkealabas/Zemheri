// Klon oyuncuda çalışır: en yakın büyük kütüğün yanına gidip taşımaya yardım eder.
using ForestSurvival; using UnityEngine; using System.Linq;
UnityEditor.EditorApplication.isPaused = false;
var nm = Unity.Netcode.NetworkManager.Singleton;
var me = nm.LocalClient.PlayerObject;
foreach (var l0 in Log.All) if (l0.CarriedByLocal) l0.ReleaseRpc();
await System.Threading.Tasks.Task.Delay(300);
var big = Log.All.First(l => l.IsBig && l.IsCarried && !l.CarriedByLocal);
var t = Terrain.activeTerrain;
var p = big.transform.position + new Vector3(0, 0, 1.6f); p.y = t.SampleHeight(p) + t.transform.position.y + 0.05f;
me.GetComponent<PlayerController>().Teleport(p);
await System.Threading.Tasks.Task.Delay(500);
big.GrabRpc();
await System.Threading.Tasks.Task.Delay(800);
return $"helpers {big.Helpers.Value} carried {big.IsCarried} me {me.transform.position:F1} log {big.transform.position:F1}";
