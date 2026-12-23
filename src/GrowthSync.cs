using System;
using System.Collections.Generic;
using UnityEngine;

namespace FarmSense
{
    /// <summary>
    /// Client-Seite der Wachstums-Abfrage: fragt den Host/Server nach der anvisierten Pflanze, merkt
    /// sich die Antwort und zaehlt die Restzeit bis zur naechsten Antwort selbst herunter.
    /// </summary>
    public static class GrowthSync
    {
        /// <summary>Abstand, in dem dieselbe Pflanze erneut abgefragt wird (Sekunden).</summary>
        const float RefreshSeconds = 3f;
        /// <summary>Mindestabstand zwischen zwei Anfragen beim Schwenken ueber ein Feld.</summary>
        const float MinRequestGap = 0.1f;
        const int MaxEntries = 512;

        class Entry
        {
            public int BlockType;
            public float SecondsLeft;
            public byte WarnCode;
            public float ReceivedAt;
        }

        static readonly Dictionary<Vector3i, Entry> entries = new Dictionary<Vector3i, Entry>();
        static readonly Dictionary<Vector3i, float> requestedAt = new Dictionary<Vector3i, float>();
        static World cacheWorld;
        static bool hostSupported;
        static float lastRequest = -1000f;

        static readonly string[] warnKeys = { "farmSenseWarnUnknown", "farmSenseWarnSoil", "farmSenseWarnLight" };

        public static byte WarnToCode(string key)
        {
            int i = Array.IndexOf(warnKeys, key);
            return (byte)(i < 0 ? 0 : i);
        }

        /// <summary>
        /// Restzeit der aktuellen Stufe laut Host. false = noch keine Antwort (oder Host ohne passende
        /// FarmSense-Version, dann ist <paramref name="hostOutdated"/> gesetzt).
        /// </summary>
        public static bool TryGet(World world, Vector3i pos, int blockType, out double secondsLeft,
            out string warnKey, out bool hostOutdated)
        {
            secondsLeft = -1;
            warnKey = "";
            UseWorld(world);
            hostOutdated = !hostSupported;
            if (!hostSupported) return false;

            Request(pos, blockType);

            Entry e;
            // Andere Blockart = Antwort gehoert zur vorigen Wachstumsstufe.
            if (!entries.TryGetValue(pos, out e) || e.BlockType != blockType) return false;

            if (e.SecondsLeft < 0f)
            {
                warnKey = warnKeys[e.WarnCode < warnKeys.Length ? e.WarnCode : 0];
                return true;
            }
            secondsLeft = Math.Max(0f, e.SecondsLeft - (Time.unscaledTime - e.ReceivedAt));
            return true;
        }

        public static void Store(World world, Vector3i pos, int blockType, float secondsLeft, byte warnCode)
        {
            UseWorld(world);
            if (entries.Count >= MaxEntries) entries.Clear();
            Entry e = new Entry();
            e.BlockType = blockType;
            e.SecondsLeft = secondsLeft;
            e.WarnCode = warnCode;
            e.ReceivedAt = Time.unscaledTime;
            entries[pos] = e;
            HudSystem.Diag("Wachstum vom Host: " + pos.ToString() + " rest=" + secondsLeft.ToString("0") + "s warn=" + warnCode);
        }

        static void Request(Vector3i pos, int blockType)
        {
            float now = Time.unscaledTime;
            float last;
            if (requestedAt.TryGetValue(pos, out last) && now - last < RefreshSeconds)
            {
                // Stufenwechsel sofort nachfragen statt bis zum naechsten Takt zu warten.
                Entry e;
                bool stageChanged = entries.TryGetValue(pos, out e) && e.BlockType != blockType && e.ReceivedAt >= last;
                if (!stageChanged || now - last < 0.5f) return;
            }
            if (now - lastRequest < MinRequestGap) return;

            if (requestedAt.Count >= MaxEntries) requestedAt.Clear();
            requestedAt[pos] = now;
            lastRequest = now;
            ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageFarmSenseGrowth>()
                .Setup(pos, blockType, -1f, 0));
        }

        /// <summary>Beim Wechsel der Welt/des Servers alles Gemerkte verwerfen.</summary>
        static void UseWorld(World world)
        {
            if (ReferenceEquals(world, cacheWorld)) return;
            cacheWorld = world;
            entries.Clear();
            requestedAt.Clear();
            lastRequest = -1000f;
            // Der Host teilt beim Verbinden mit, welche Pakete er kennt. Ein unbekanntes Paket zu
            // senden wuerde eine Ausnahme ausloesen (NetPackageManager.GetPackageId).
            Type[] known = NetPackageManager.PackageMappings;
            hostSupported = known != null && Array.IndexOf(known, typeof(NetPackageFarmSenseGrowth)) >= 0;
            if (!hostSupported)
                Log.Warning("[FarmSense] Der Host hat keine passende FarmSense-Version (mindestens 1.0.5) – Wachstum unbekannt.");
        }
    }
}
