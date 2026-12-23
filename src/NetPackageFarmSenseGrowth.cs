using System;

namespace FarmSense
{
    /// <summary>
    /// Wachstums-Abfrage fuer Mitspieler. Client -&gt; Server: "Wie steht die Pflanze bei Position P?",
    /// Server -&gt; Client: dieselbe Paketklasse mit ausgefuelltem Ergebnis.
    /// <para>
    /// Grund: <c>BlockPlantGrowing.OnBlockAdded</c> (V 3.5.0 b16) legt den Ticker-Eintrag nur bei
    /// <c>!_world.IsRemote()</c> an – auf dem Client ist <c>scheduledTicksDict</c> fuer Pflanzen leer.
    /// </para>
    /// </summary>
    public class NetPackageFarmSenseGrowth : NetPackage
    {
        private Vector3i blockPos;
        private int blockType;
        private float secondsLeft;   // Rest der aktuellen Stufe; < 0 = waechst nicht
        private byte warnCode;

        public NetPackageFarmSenseGrowth Setup(Vector3i _blockPos, int _blockType, float _secondsLeft, byte _warnCode)
        {
            blockPos = _blockPos;
            blockType = _blockType;
            secondsLeft = _secondsLeft;
            warnCode = _warnCode;
            return this;
        }

        public override NetPackageDirection PackageDirection { get { return NetPackageDirection.Both; } }
        public override bool AllowedBeforeAuth { get { return false; } }

        public override void read(PooledBinaryReader _reader)
        {
            blockPos = new Vector3i(_reader.ReadInt32(), _reader.ReadInt32(), _reader.ReadInt32());
            blockType = _reader.ReadInt32();
            secondsLeft = _reader.ReadSingle();
            warnCode = _reader.ReadByte();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            _writer.Write(blockPos.x);
            _writer.Write(blockPos.y);
            _writer.Write(blockPos.z);
            _writer.Write(blockType);
            _writer.Write(secondsLeft);
            _writer.Write(warnCode);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            try
            {
                if (_world == null || ConnectionManager.Instance == null) return;

                if (!ConnectionManager.Instance.IsServer)
                {
                    GrowthSync.Store(_world, blockPos, blockType, secondsLeft, warnCode);
                    return;
                }

                if (Sender == null) return;
                BlockValue bv = _world.GetBlock(blockPos);
                if (!(bv.Block is BlockPlantGrowing)) return;

                double rest = CropRegistry.RemainingInStage(_world, blockPos, bv);
                byte warn = rest < 0 ? GrowthSync.WarnToCode(CropRegistry.WarnReason(_world, blockPos, bv)) : (byte)0;
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageFarmSenseGrowth>()
                    .Setup(blockPos, bv.type, (float)rest, warn));
            }
            catch (Exception e)
            {
                Log.Warning("[FarmSense] Wachstums-Abfrage fehlgeschlagen: " + e.Message);
            }
        }
    }
}
