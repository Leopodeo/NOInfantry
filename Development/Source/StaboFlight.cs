using System;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Positions use the game's global coordinates so origin shifts during flight
    // cannot move a squad away from its aircraft or its assigned set-down point.
    internal sealed class StaboFlight
    {
        internal enum Stage : byte { Lifting, Suspended, Lowering }
        internal Stage Phase;
        internal float Progress, AftOffset, LandingYaw;
        internal bool Handover, Recovering, GroundSetDown, SetDownBlocked;
        internal float NextGroundProbe, DesiredAftOffset, NextSetDownAttempt;
        internal GlobalPosition StartRoot, Landing;
        internal GlobalPosition[] StartFeet, LandingFeet;
        internal Vector3[] RenderedFeet;
        internal LineRenderer[] Lines;

        internal static StaboFlight Begin(Squad squad)
        {
            var state = new StaboFlight { StartRoot = squad.transform.position.ToGlobalPosition() };
            state.SampleStart(squad);
            return state;
        }

        internal void SampleStart(Squad squad)
        {
            StartFeet = new GlobalPosition[squad.Members.Length];
            for (int i = 0; i < StartFeet.Length; i++)
                StartFeet[i] = squad.Members[i].Part.transform.position.ToGlobalPosition();
        }

        internal void Write(BinaryWriter writer, int count)
        {
            writer.Write((byte)Phase);
            writer.Write(Progress);
            writer.Write(AftOffset);
            WritePoint(writer, StartRoot);
            if (Phase != Stage.Suspended)
                for (int i = 0; i < count; i++) WritePoint(writer, StartFeet[i]);
            if (Phase != Stage.Lowering) return;
            writer.Write(LandingYaw);
            WritePoint(writer, Landing);
            for (int i = 0; i < count; i++) WritePoint(writer, LandingFeet[i]);
        }

        internal static StaboFlight Read(BinaryReader reader, int count)
        {
            var state = new StaboFlight
            {
                Phase = (Stage)reader.ReadByte(), Progress = reader.ReadSingle(),
                AftOffset = reader.ReadSingle(), StartRoot = ReadPoint(reader)
            };
            if (state.Phase > Stage.Lowering || !Valid(state.Progress, 0, 1) || !Valid(state.AftOffset, 0, 40))
                throw new InvalidDataException("Invalid external extraction state.");
            if (state.Phase != Stage.Suspended)
            {
                state.StartFeet = new GlobalPosition[count];
                for (int i = 0; i < count; i++) state.StartFeet[i] = ReadPoint(reader);
            }
            if (state.Phase != Stage.Lowering) return state;
            state.LandingYaw = reader.ReadSingle();
            if (!Valid(state.LandingYaw, 0, 360)) throw new InvalidDataException("Invalid external landing direction.");
            state.Landing = ReadPoint(reader);
            state.LandingFeet = new GlobalPosition[count];
            for (int i = 0; i < count; i++) state.LandingFeet[i] = ReadPoint(reader);
            return state;
        }

        internal void UpdateFrom(StaboFlight state)
        {
            Phase = state.Phase;
            Progress = state.Progress;
            AftOffset = state.AftOffset;
            StartRoot = state.StartRoot;
            StartFeet = state.StartFeet;
            Landing = state.Landing;
            LandingYaw = state.LandingYaw;
            LandingFeet = state.LandingFeet;
        }

        private static bool Valid(float value, float min, float max) => value >= min && value <= max;
        private static void WritePoint(BinaryWriter writer, GlobalPosition point)
        { writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); }

        private static GlobalPosition ReadPoint(BinaryReader reader)
        {
            float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
            if (!Valid(x, -1000000, 1000000) || !Valid(y, -1000000, 1000000) || !Valid(z, -1000000, 1000000))
                throw new InvalidDataException("Invalid external extraction position.");
            return new GlobalPosition(x, y, z);
        }

        internal void Clean()
        {
            if (Lines == null) return;
            foreach (var line in Lines)
                if (line != null) UnityEngine.Object.Destroy(line.gameObject);
            Lines = null;
        }
    }
}
