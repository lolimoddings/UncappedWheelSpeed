using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI.Network;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Sync;

namespace UncappedWheelSpeed
{
    // Holds a suspension's speed limit in a sync property of our own. The vanilla m_speedLimit property rejects every
    // value above 360 km/h that a client sends, and mods cannot change that check, so the terminal reads and writes this
    // property instead, and the server copies it onto the vanilla one with a local set, which is not validated and still
    // replicates to every client. Being a property of the block itself, it gets vanilla's permission checks and batching.
    [MyEntityComponentDescriptor(typeof(MyObjectBuilder_MotorSuspension), false)]
    public class SuspensionSpeedLimit : MyGameLogicComponent
    {
        // The engine creates and assigns this when the component is attached, before Init. It must not be readonly: mod
        // assemblies have no generated SyncComposer, and the engine's fallback for readonly fields looks for a public
        // constructor, which MySync does not have. The "= null" only silences CS0649, as the game's compiler rejects #pragma.
        // ReSharper disable once FieldCanBeMadeReadOnly.Local
        private MySync<float, SyncDirection.BothWays> _kmh = null;
        private IMyTerminalBlock _block;
        private float _lastVanillaKmh;
        private bool _ready;

        public override void Init(MyObjectBuilder_EntityBase objectBuilder)
        {
            _block = (IMyTerminalBlock)Entity;
            _kmh.Validate = IsInRange;
            NeedsUpdate |= MyEntityUpdateEnum.BEFORE_NEXT_FRAME;
        }

        // Not in Init: the block loads its own properties after GameLogic.Init, and the vanilla terminal controls only
        // exist once a suspension has gone through BeforeGameLogicInit.
        public override void UpdateOnceBeforeFrame()
        {
            if (!SpeedLimitSlider.TryPatch())
                return;
            _lastVanillaKmh = SpeedLimitSlider.GetVanilla(_block);
            // Replicates from the server as usual; on a client it stays local until the server's value arrives.
            _kmh.SetLocalValue(_lastVanillaKmh);
            if (MyAPIGateway.Multiplayer.IsServer)
            {
                _kmh.ValueChanged += CopyToVanilla;
                _block.PropertiesChanged += CopyFromVanilla;
            }
            _ready = true;
        }

        // Null until the block is wired up, so that the slider handles it the vanilla way meanwhile.
        public static SuspensionSpeedLimit Of(IMyTerminalBlock block)
        {
            var logic = block.GameLogic?.GetAs<SuspensionSpeedLimit>();
            return logic != null && logic._ready ? logic : null;
        }

        // Setting this on a client is a request: the server validates it and answers with the value it kept.
        public float Kmh
        {
            get { return _kmh.Value; }
            set { _kmh.Value = SpeedLimitSlider.Clamp(_block, value); }
        }

        private bool IsInRange(float kmh) => kmh >= 0f && kmh <= SpeedLimitSlider.MaxKmh(_block);

        private void CopyToVanilla(MySync<float, SyncDirection.BothWays> sync) => SpeedLimitSlider.SetVanilla(_block, sync.Value);

        // Keeps writes that bypass the slider, e.g. from plugins, visible to the terminal. PropertiesChanged fires for every
        // property, and for ours before MySync.ValueChanged: copying unconditionally would overwrite an incoming value with
        // the old vanilla one before CopyToVanilla sees it, so only an actual change of the vanilla value counts.
        private void CopyFromVanilla(IMyTerminalBlock block)
        {
            var kmh = SpeedLimitSlider.GetVanilla(_block);
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (kmh == _lastVanillaKmh)
                return;
            _lastVanillaKmh = kmh;
            _kmh.Value = kmh;
        }
    }
}
