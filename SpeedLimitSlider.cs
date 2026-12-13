using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Definitions;
using Sandbox.Game.Localization;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage;
using VRage.Game;

namespace UncappedWheelSpeed
{
    // The vanilla "Speed Limit" slider of suspensions, rewired once per session to read and write SuspensionSpeedLimit,
    // with a wider range and a writer to match. Mod assemblies are compiled anew for every session, so these fields live
    // exactly as long as the terminal controls they refer to, which the game also recreates for every session.
    internal static class SpeedLimitSlider
    {
        private const float VanillaMaxKmh = 360f;
        private const float HardMaxKmh = 3600f;
        private const float KmhPerMps = 3.6f;

        private static Func<IMyTerminalBlock, float> s_getVanilla;
        private static Action<IMyTerminalBlock, float> s_setVanilla;

        // Must not run before a suspension exists: GetControls registers an empty control list for a block type whose
        // controls were not created yet, and that type's own controls are then never created for the rest of the session.
        public static bool TryPatch()
        {
            if (s_setVanilla != null)
                return true;
            List<IMyTerminalControl> controls;
            MyAPIGateway.TerminalControls.GetControls<IMyMotorSuspension>(out controls);
            var slider = controls.Find(c => c.Id == "Speed Limit") as IMyTerminalControlSlider;
            if (slider == null)
                return false;
            s_getVanilla = slider.Getter;
            s_setVanilla = slider.Setter;
            slider.SetLimits(block => 0f, MaxKmh);
            slider.Getter = Get;
            slider.Setter = Set;
            slider.Writer = Write;
            return true;
        }

        public static float GetVanilla(IMyTerminalBlock block) => s_getVanilla(block);

        public static void SetVanilla(IMyTerminalBlock block, float kmh) => s_setVanilla(block, kmh);

        // Where the limit stops mattering, but never below vanilla and never above a hard cap. The cap is not a stable speed:
        // wheels get unstable well below it (1x1 from about 150 m/s, 5x5 before 1000 m/s). Wheels are exempt from the grid
        // angular velocity cap (MyMotorSuspension.CreateConstraint sets float.MaxValue) and their propulsion does not fade
        // with speed (MyFakes.SUSPENSION_POWER_RATIO is off), so this limit is the only thing that stops them.
        public static float MaxKmh(IMyTerminalBlock block) => Math.Min(HardMaxKmh, Math.Max(VanillaMaxKmh, WorldMaxKmh(block)));

        // NaN and negative values become 0.
        public static float Clamp(IMyTerminalBlock block, float kmh) => kmh > 0f ? Math.Min(kmh, MaxKmh(block)) : 0f;

        // The grid cannot move faster than this, so a limit at or above it no longer binds.
        private static float WorldMaxKmh(IMyTerminalBlock block)
        {
            var environment = MyDefinitionManager.Static.EnvironmentDefinition;
            var mps = block.CubeGrid.GridSizeEnum == MyCubeSize.Large ? environment.LargeShipMaxSpeed : environment.SmallShipMaxSpeed;
            return mps * KmhPerMps;
        }

        private static float Get(IMyTerminalBlock block)
        {
            var logic = SuspensionSpeedLimit.Of(block);
            return logic?.Kmh ?? s_getVanilla(block);
        }

        private static void Set(IMyTerminalBlock block, float kmh)
        {
            var logic = SuspensionSpeedLimit.Of(block);
            if (logic != null)
                logic.Kmh = kmh;
            else
                s_setVanilla(block, kmh);
        }

        // The vanilla writer with its hardcoded 360 replaced by the speed at which the limit stops binding, so a vanilla
        // world reads exactly as before and the safety cap of a fast world reads as the real limit it is. Integers only:
        // toolbar text goes through CompactWriterMethod, which deletes everything after the first '.' or ','.
        private static void Write(IMyTerminalBlock block, StringBuilder text)
        {
            var kmh = Get(block);
            if (kmh >= WorldMaxKmh(block))
            {
                text.Append(MyTexts.GetString(MySpaceTexts.BlockPropertyValue_MotorAngleUnlimited));
                return;
            }
            text.Append((long)(kmh / KmhPerMps)).Append(MyTexts.GetString(MySpaceTexts.MeasurementUnit_Mps))
                .Append(" (").Append((long)kmh).Append(MyTexts.GetString(MySpaceTexts.MeasurementUnit_Kmph)).Append(')');
        }
    }
}
