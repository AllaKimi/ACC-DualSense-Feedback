using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using ACCDualSenseFeedback.Haptics;
using ACCDualSenseFeedback.Lighting;
using ACCDualSenseFeedback.Telemetry;

internal static class EvoAdaptationChecks
{
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    public static void Run(Action<string, Action> check)
    {
        check("EVO physics reader opens acevo_pmf_physics and decodes its 800-byte layout", () =>
        {
            const string name = @"Local\acevo_pmf_physics";
            using var map = MemoryMappedFile.CreateNew(name, 800, MemoryMappedFileAccess.ReadWrite);
            using var view = map.CreateViewAccessor(0, 800, MemoryMappedFileAccess.ReadWrite);
            view.Write(4, 0.73f);        // gas
            view.Write(8, 0.41f);        // brake
            view.Write(16, 4);           // gear
            view.Write(20, 6123);        // rpms
            view.Write(24, -0.21f);      // steerAngle
            view.Write(28, 143.5f);      // speedKmh
            view.Write(204, 0.37f);      // tc (EVO: intervention strength)
            view.Write(252, 0.52f);      // abs (EVO: intervention strength)
            view.Write(588, 7600);       // currentMaxRpm
            view.Write(640, 0.19f);      // slipRatio FL
            view.Write(672, 1);          // tcInAction
            view.Write(676, 1);          // absInAction
            view.Write(716, 1830f);      // brake torque FL (ACC slot: brake pressure)
            view.Write(780, 1);          // isEngineRunning
            view.Write(784, 0.14f);      // kerbVibration
            view.Write(788, 0.31f);      // slipVibrations
            view.Write(792, 0.46f);      // roadVibrations (ACC slot: GVibration)
            view.Write(796, 0.27f);      // absVibrations
            view.Write(0, 77);           // packetId last, as a live producer would

            using var reader = new AccSharedMemoryReader(GameKind.Evo);
            Assert(reader.Game == GameKind.Evo, "reader did not retain its EVO backend");
            Assert(reader.TryConnect(), "EVO physics mapping was not opened");
            Assert(reader.TryReadLatest(out TelemetrySnapshot t), "EVO physics packet was not read");
            Assert(t.PacketId == 77 && t.Gas == 0.73f && t.Brake == 0.41f, "EVO controls were misread");
            Assert(t.Gear == 4 && t.Rpm == 6123 && t.CurrentMaxRpm == 7600 && t.IsEngineRunning == 1,
                "EVO drivetrain fields were misread");
            Assert(t.SpeedKmh == 143.5f && t.SteerAngle == -0.21f, "EVO motion fields were misread");
            Assert(t.TcIntervention == 0.37f && t.AbsLevel == 0.52f, "EVO intervention strengths were misread");
            Assert(t.Tc == 1f && t.Abs == 1f, "EVO in-action flags were misread");
            Assert(t.SlipRatioFl == 0.19f, "EVO per-wheel slip ratio was misread");
            Assert(t.KerbVibration == 0.14f && t.SlipVibration == 0.31f
                && t.GVibration == 0.46f && t.AbsVibration == 0.27f,
                "EVO vibration channels were misread");
            Assert(t.BrakePressureFl == 1830f, "EVO brake-torque slot was not captured under its shared offset");
        });

        check("EVO fallback lighting works from physics CurrentMaxRpm without ACC metadata", () =>
        {
            var snapshot = new TelemetrySnapshot
            {
                Rpm = 7000,
                CurrentMaxRpm = 8000,
                IsEngineRunning = 1,
                SpeedKmh = 120f,
                Gas = 0.8f,
                Gear = 4
            };
            var shift = new AccShiftCue().Update(snapshot, "", 0, FeedbackTuning.Neutral);
            Assert(!shift.Calibrated, "EVO must not claim an ACC native shift profile");
            RpmLightFrame lights = new RpmLightEngine().Compute(snapshot, (long)Stopwatch.Frequency,
                RpmLightSettings.Default, snapshot.CurrentMaxRpm, default, shift);
            Assert(lights != RpmLightFrame.Off, "EVO physics RPM fallback did not light the controller");
            Assert(lights.PlayerMask != 0, "EVO fallback did not advance the five white LEDs");
        });
    }
}
