using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Oyunu kurma (host) ve katılma (IP ile). Sunucu, katılan her oyuncuya
    /// kamp etrafındaki bir doğma noktasını bağlantı onayı sırasında atar.
    /// Not: Sonraki adımda bu, kod ile katılma (Relay) ile değiştirilecek.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class NetworkBootstrap : MonoBehaviour
    {
        public const ushort Port = 7777;
        public const int MaxPlayers = 4;

        NetworkManager nm;
        int joinedCount;

        [Tooltip("Multiplayer Play Mode'daki sanal oyuncular otomatik olarak 127.0.0.1'e katılır (sadece editörde).")]
        public bool autoJoinVirtualPlayers = true;

        void Awake()
        {
            nm = GetComponent<NetworkManager>();
            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = Approve;
        }

#if UNITY_EDITOR
        System.Collections.IEnumerator Start()
        {
            if (!autoJoinVirtualPlayers || Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) yield break;
            // Ana editörün oyunu kurması için bekle, sonra bağlanana kadar dene
            while (!nm.IsClient)
            {
                yield return new WaitForSeconds(2f);
                if (!nm.IsClient && !nm.ShutdownInProgress) Join("127.0.0.1");
                yield return new WaitForSeconds(3f);
                if (!nm.IsConnectedClient && nm.IsClient) nm.Shutdown();
            }
        }
#endif

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            var gm = GameManager.Instance;
            bool full = nm.ConnectedClientsIds.Count >= MaxPlayers;
            bool started = gm != null && gm.Phase.Value != DayPhase.Lobby;

            if (full || started)
            {
                response.Approved = false;
                response.Reason = full ? "Oyun dolu." : "Oyun zaten başladı.";
                return;
            }

            response.Approved = true;
            response.CreatePlayerObject = true;
            response.Position = gm != null ? gm.SpawnPointFor(joinedCount) : new Vector3(joinedCount * 2f, 1f, 0f);
            response.Rotation = Quaternion.identity;
            joinedCount++;
        }

        public bool Host()
        {
            joinedCount = 0;
            Transport().SetConnectionData("0.0.0.0", Port, "0.0.0.0");
            return nm.StartHost();
        }

        public bool Join(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) address = "127.0.0.1";
            Transport().SetConnectionData(address.Trim(), Port);
            return nm.StartClient();
        }

        public void Leave()
        {
            nm.Shutdown();
            PlayerController.LockCursor(false);
        }

        UnityTransport Transport() => nm.GetComponent<UnityTransport>();
    }
}
