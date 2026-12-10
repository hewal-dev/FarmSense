using System;
using UnityEngine;

namespace FarmSense
{
    /// <summary>
    /// Netzwerkpaket Server -&gt; Client: "Die Ernte bei Position P ist bestaetigt, der Block ist entfernt."
    /// Der Client, der geerntet hat, legt daraufhin die Items in sein eigenes Inventar
    /// (siehe <see cref="HarvestLogic.ApplyLocalGrant"/>).
    /// <para>
    /// Warum der Umweg: <c>GameUtils.collectHarvestedItem</c> (V 3.4.0 b10) arbeitet ausschliesslich auf
    /// dem <c>EntityPlayerLocal</c> – IL: <c>invData.holdingEntity</c> -&gt; <c>isinst EntityPlayerLocal</c>
    /// -&gt; <c>LocalPlayerUI.GetUIForPlayer(...)</c> -&gt; <c>xui.PlayerInventory.AddItem(...)</c>, danach
    /// <c>QuestEventManager.HarvestedItem</c> und <c>Progression.AddLevelExp("_xpFromHarvesting")</c>.
    /// Auf dem Dedicated Server existiert fuer einen entfernten Spieler keine dieser Instanzen; Items,
    /// die der Server in <c>EntityPlayer.bag</c> legt, erreicht den Client nicht, weil der
    /// Inventar-Abgleich nur in Richtung Client -&gt; Server laeuft (<c>NetPackagePlayerInventory</c>,
    /// aufgerufen aus <c>GameManager.doSendLocalPlayerData</c>/<c>doSendLocalInventory</c>).
    /// </para>
    /// <para>Das Paket wird beim ersten Zugriff auf <c>NetPackageManager</c> automatisch registriert:
    /// dessen <c>.cctor</c> sammelt per
    /// <c>ReflectionHelpers.FindTypesImplementingBase(typeof(NetPackage))</c> alle geladenen
    /// NetPackage-Typen; die Mod-Assemblys sind zu diesem Zeitpunkt bereits geladen
    /// (Log: Mod-Ladezeilen vor "NetPackageManager Init").</para>
    /// </summary>
    public class NetPackageFarmSenseHarvestDone : NetPackage
    {
        private int playerEntityId;
        private Vector3i blockPos;
        private int blockType;

        public NetPackageFarmSenseHarvestDone Setup(int _playerEntityId, Vector3i _blockPos, int _blockType)
        {
            playerEntityId = _playerEntityId;
            blockPos = _blockPos;
            blockType = _blockType;
            return this;
        }

        // Nur Server -> Client. Die Gegenrichtung (Client -> Server) ist NetPackageFarmSenseHarvest.
        public override NetPackageDirection PackageDirection { get { return NetPackageDirection.ToClient; } }
        public override bool AllowedBeforeAuth { get { return false; } }

        public override void read(PooledBinaryReader _reader)
        {
            playerEntityId = _reader.ReadInt32();
            blockPos = new Vector3i(_reader.ReadInt16(), _reader.ReadInt16(), _reader.ReadInt16());
            blockType = _reader.ReadInt32();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            _writer.Write(playerEntityId);
            _writer.Write((short)blockPos.x);
            _writer.Write((short)blockPos.y);
            _writer.Write((short)blockPos.z);
            _writer.Write(blockType);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            try
            {
                if (ConnectionManager.Instance == null || ConnectionManager.Instance.IsServer) return;

                World world = _world;
                if (world == null && GameManager.Instance != null) world = GameManager.Instance.World;
                if (world == null) return;

                // Auf dem Client ist nur der eigene Spieler ein EntityPlayerLocal; entfernte Spieler
                // sind dort EntityPlayer. Beide Wege absichern, damit nie der falsche Spieler Items bekommt.
                EntityPlayerLocal local = world.GetEntity(playerEntityId) as EntityPlayerLocal;
                if (local == null) local = world.GetPrimaryPlayer();
                if (local == null)
                {
                    HarvestLogic.Diag("Ernte-Bestaetigung: kein lokaler Spieler gefunden (entityId " + playerEntityId + ")");
                    return;
                }

                HarvestLogic.ApplyLocalGrant(world, blockPos, blockType, local);
            }
            catch (Exception e)
            {
                Log.Warning("[FarmSense] Ernte-Bestaetigung fehlgeschlagen: " + e.Message);
            }
        }
    }
}
