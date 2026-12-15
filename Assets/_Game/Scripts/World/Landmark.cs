using System.Collections.Generic;
using UnityEngine;

namespace ForestSurvival
{
    public enum LandmarkKind : byte { Cabin, Car, Tower }

    /// <summary>
    /// Haritadaki belirgin yerler (avcı kulübesi, kaza yapmış araba, avcı kulesi). Sahneye yerleştirilir;
    /// GameManager görev zincirinde bunları kullanır (akü kulübede, benzin arabadan çekilir).
    /// </summary>
    public class Landmark : MonoBehaviour
    {
        public LandmarkKind kind;
        [Tooltip("Kulübe: akünün durduğu yer · Araba: çekilen benzinin bırakılacağı yer")] public Transform spot;
        [Tooltip("Kulübe: kapının dış tarafındaki nokta (anahtar buraya getirilir)")] public Transform doorPoint;

        public static readonly List<Landmark> All = new();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        public static Landmark Find(LandmarkKind k)
        {
            foreach (var l in All) if (l != null && l.kind == k) return l;
            return null;
        }
    }

    /// <summary>Kulübenin kilitli kapısı: anahtar getirilince açılır (her istemcide GameManager.CabinUnlocked'a bakar).</summary>
    public class CabinDoor : MonoBehaviour
    {
        public Collider blocker;
        public Transform leaf;      // dönen kapı kanadı
        float open;
        bool wasOpen;

        void Update()
        {
            var gm = GameManager.Instance;
            bool unlocked = gm != null && gm.IsSpawned && gm.CabinUnlocked.Value;
            open = Mathf.MoveTowards(open, unlocked ? 1f : 0f, Time.deltaTime * 1.2f);
            if (blocker != null) blocker.enabled = !unlocked;
            if (leaf != null) leaf.localRotation = Quaternion.Euler(0f, Ease.OutCubic(open) * 100f, 0f);
            if (unlocked && !wasOpen)
            {
                GameAudio.Play("grind", transform.position, 0.6f, 0.1f);
                GameAudio.Play("click", transform.position, 1f);
            }
            wasOpen = unlocked;
        }
    }

    /// <summary>Kaza yapmış arabanın deposu: E basılı tutularak benzin çekilir (gürültülü).</summary>
    public class SiphonPoint : MonoBehaviour { }

    /// <summary>Demir çivi kutusu: E ile bir çivi alınır (Albastı'ya karşı).</summary>
    public class IronBox : MonoBehaviour { }
}
