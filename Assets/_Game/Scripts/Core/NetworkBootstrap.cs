using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Oyunu kurma ve katılma. İki yol var:
    ///  · İnternet: Unity Multiplayer Services oturumu + Relay. Kurucu bir katılma kodu alır, arkadaşlar kodu girer.
    ///  · Aynı ağ: IP adresi ile (port 7777).
    /// Sunucu, katılan her oyuncuya bağlantı onayı sırasında bir doğma noktası atar.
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
#if !UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-zemheri-shot") { StartCoroutine(ShotTest(args[i + 1])); break; }
#endif
        }

#if UNITY_EDITOR
        System.Collections.IEnumerator Start()
        {
            if (!autoJoinVirtualPlayers || Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) yield break;
            // Ana editörün oyunu kurması için bekle, sonra bağlanana kadar dene
            while (!nm.IsClient)
            {
                yield return new WaitForSeconds(2f);
                if (Busy || session != null) yield break;   // internet oturumu kullanılıyor
                if (!nm.IsClient && !nm.ShutdownInProgress) Join("127.0.0.1");
                yield return new WaitForSeconds(3f);
                if (!nm.IsConnectedClient && nm.IsClient) nm.Shutdown();
            }
        }
#endif

        /// <summary>Derlenmiş oyunu denetlemek için: Zemheri.exe -zemheri-shot C:\yol\resim.png
        /// Oyunu kurar, geceyi başlatır, birkaç saniye bekleyip ekran görüntüsü alır ve kapanır.</summary>
        System.Collections.IEnumerator ShotTest(string path)
        {
            yield return new WaitForSeconds(3f);
            ScreenCapture.CaptureScreenshot(path.Replace(".png", "_menu.png"));
            yield return new WaitForSeconds(1f);
            Host();
            yield return new WaitForSeconds(2f);
            var gm = GameManager.Instance;
            if (gm != null) gm.StartCampaign(1, 1);
            yield return new WaitForSeconds(14f);
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSeconds(2f);
            Application.Quit();
        }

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

        // ---------- İnternet (oturum + Relay) ----------
        public static string SessionCode { get; private set; } = "";
        public static string OnlineStatus { get; private set; } = "";
        public static bool Busy { get; private set; }
        ISession session;

        async Task StopNetwork()
        {
            // Editördeki otomatik IP katılımı internet oturumuyla çakışmasın
            autoJoinVirtualPlayers = false;
            StopAllCoroutines();
            if (nm.IsListening) nm.Shutdown();
            for (int i = 0; i < 50 && (nm.ShutdownInProgress || nm.IsListening); i++) await Task.Delay(100);
        }

        async Task<bool> EnsureSignedIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var opts = new InitializationOptions();
#if UNITY_EDITOR
                // Multiplayer Play Mode kopyaları ayrı anonim hesap kullansın
                opts.SetProfile("p" + Mathf.Abs(Application.dataPath.GetHashCode() % 100000));
#endif
                await UnityServices.InitializeAsync(opts);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            return AuthenticationService.Instance.IsSignedIn;
        }

        /// <summary>İnternette oyun kurar; başarılıysa SessionCode dolar ve NGO host olarak başlar.</summary>
        public async void HostOnline()
        {
            if (Busy) return;
            Busy = true; OnlineStatus = "Sunucuya bağlanılıyor..."; SessionCode = "";
            try
            {
                await StopNetwork();
                await EnsureSignedIn();
                OnlineStatus = "Oyun kuruluyor...";
                joinedCount = 0;
                var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
                session = await MultiplayerService.Instance.CreateSessionAsync(options);
                SessionCode = session.Code ?? "";
                OnlineStatus = "";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Oturum] Kurulamadı: " + e.Message);
                OnlineStatus = "İnternette kurulamadı: " + Short(e.Message);
                session = null;
            }
            finally { Busy = false; }
        }

        /// <summary>Katılma koduyla internetteki oyuna katılır.</summary>
        public async void JoinOnline(string code)
        {
            if (Busy) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { OnlineStatus = "Kodu yaz."; return; }
            Busy = true; OnlineStatus = "Katılınıyor..."; SessionCode = "";
            try
            {
                await StopNetwork();
                await EnsureSignedIn();
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                SessionCode = session.Code ?? code;
                OnlineStatus = "";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Oturum] Katılınamadı: " + e.Message);
                OnlineStatus = "Katılınamadı: " + Short(e.Message);
                session = null;
            }
            finally { Busy = false; }
        }

        static string Short(string m)
        {
            if (string.IsNullOrEmpty(m)) return "bilinmeyen hata";
            if (m.Contains("not found", StringComparison.OrdinalIgnoreCase)) return "kod bulunamadı.";
            if (m.Contains("full", StringComparison.OrdinalIgnoreCase)) return "oyun dolu.";
            return m.Length > 80 ? m.Substring(0, 80) + "…" : m;
        }

        public void Leave()
        {
            var s = session; session = null; SessionCode = ""; OnlineStatus = "";
            if (s != null)
            {
                try { _ = s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning(e.Message); }
            }
            if (nm.IsListening) nm.Shutdown();
            PlayerController.LockCursor(false);
        }

        UnityTransport Transport() => nm.GetComponent<UnityTransport>();
    }
}
