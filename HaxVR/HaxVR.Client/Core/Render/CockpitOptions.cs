using System.Globalization;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

internal sealed class CockpitOptions
{

    internal int EyeFloor, EyeWidth;
    internal int CameraRate=4;
    internal bool InvertLook=true;
    internal bool ProgressiveThrottle=true;
    internal float LookAxis(float stickY)=>InvertLook?-stickY:stickY;
    internal int LeftSensitivity=100,RightSensitivity=100;
    internal float LeftTravel=>.11f*100f/LeftSensitivity;
    internal float RightTravel=>.06f*100f/RightSensitivity;
    internal float RollTravel=>(.65f/1.5f)*100f/RightSensitivity;
    internal static readonly string[] Seats=["FighterCockpit","Cockpit","FlightSeat","ControlSeat","Passenger"];
    internal static volatile CockpitOptions Current = new();
    internal struct SeatPosition { internal float Height,Right,Forward; }
    private SeatPosition[] _positions=new SeatPosition[5];
    internal static int SeatIndex(string name)
    {
        int i=Array.IndexOf(Seats,name);
        return i<0?4:i;
    }
    internal SeatPosition Position(string name)=>_positions[SeatIndex(name)];
    internal ref SeatPosition Edit(int index)=>ref _positions[index];
    internal CockpitOptions Copy()
    {
        var copy=(CockpitOptions)MemberwiseClone();
        copy._positions=(SeatPosition[])_positions.Clone();
        return copy;
    }

    internal void Save()
    {
        static int Cm(float value)=>(int)MathF.Round(value*100);
        string[] rows=[
            $"Grip={Grip}",$"CameraRate={CameraRate}",$"InvertLook={InvertLook}",$"ProgressiveThrottle={ProgressiveThrottle}",$"LeftSensitivity={LeftSensitivity}",$"RightSensitivity={RightSensitivity}",$"Hands={Hands}",$"NativeArms={NativeArms}",$"Gamepad={Gamepad}",$"WalkVR={WalkVR}",$"SeatedVR={SeatedVR}",
            $"PinToolbar={PinToolbar}",$"Sound={Sound}",$"ScreenPixels={ScreenPixels}",$"ScreenWidth={Cm(ScreenWidth)}",$"ScreenDistance={Cm(ScreenDistance)}",
            $"ScreenY={Cm(ScreenY)}",$"Curvature={Cm(Curvature)}",
            $"Width={Cm(Width)}",$"Distance={Cm(Distance)}",$"HudY={Cm(HudY)}",
            $"Reach={Cm(Reach)}",$"Drop={Cm(Drop)}",$"EyeWidth={EyeWidth}",$"EyeFloor={EyeFloor}"
        ];
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        var lines=new List<string>(rows);
        foreach (string seat in Seats)
        {
            var p=Position(seat);
            lines.Add($"{seat}Height={Cm(p.Height)}");
            lines.Add($"{seat}Right={Cm(p.Right)}");
            lines.Add($"{seat}Forward={Cm(p.Forward)}");
        }
        File.WriteAllLines(FileName+".tmp",lines);
        File.Move(FileName+".tmp",FileName,true);
    }
    internal string Grip = "TapHold";
    internal float Width = 1.42f, Distance = 1.15f, HudY = -.05f;
    internal float Reach = .34f, Drop = .30f;
    internal bool Hands = true, NativeArms = true, Gamepad = true;

    internal bool Sound = true;
    internal float ScreenWidth=2.4f, ScreenDistance=1.8f, ScreenY, Curvature;
    internal int ScreenPixels;
    internal bool WalkVR;
    internal bool SeatedVR=true;
    internal bool PinToolbar=true;
    internal static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "prototype-engineers","SeatedVR.ini");

    private CockpitOptions()
    {
        Array.Fill(_positions,new SeatPosition { Height=-.10f,Forward=.12f });
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "prototype-engineers", "SeatedVR.ini");
            if (!File.Exists(path)) return;
            // Import legacy global offsets first. Seat-specific values win in any file order.
            foreach (string row in File.ReadLines(path).OrderBy(line=>line.StartsWith("Height=") || line.StartsWith("Right=") || line.StartsWith("Forward=")?0:1))
            {
                var kv = row.Split('=', 2);
                if (kv.Length != 2) continue;
                if (kv[0] == "Grip" && kv[1] is "TapHold" or "Hold" or "Toggle" or "Off") Grip = kv[1];
                if (kv[0] == "ProgressiveThrottle") ProgressiveThrottle = kv[1] != "False";
                if (kv[0] == "InvertLook") InvertLook = kv[1] != "False";
                if (kv[0] == "WalkVR") WalkVR = kv[1] == "True";
                if (kv[0] == "SeatedVR") SeatedVR = kv[1] != "False";
                if (kv[0] == "PinToolbar") PinToolbar = kv[1] != "False";
                if (kv[0] == "Gamepad") Gamepad = kv[1] != "False";
                if (kv[0] == "NativeArms") NativeArms = kv[1] != "False";
                if (kv[0] == "Sound") Sound = kv[1] != "False";
                if (kv[0] == "Hands") Hands = kv[1] != "False";
                if (!float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float cm) || !float.IsFinite(cm)) continue;
                float m = cm * .01f;
                switch (kv[0])
                {
                    case "CameraRate": CameraRate=(int)cm is 2 or 4 or 8 ? (int)cm : 4; break;
                    case "LeftSensitivity": LeftSensitivity=Math.Clamp((int)cm,50,300); break;
                    case "RightSensitivity": RightSensitivity=Math.Clamp((int)cm,50,300); break;
                    case "EyeWidth": EyeWidth=(int)cm is 1600 or 1920 or 2160 or 2304 or 2560 or 2880 ? (int)cm : 0; break;
                    case "EyeFloor": EyeFloor=Math.Clamp((int)cm,0,100); break;
                    case "ScreenWidth": ScreenWidth=Math.Clamp(m,.6f,6f); break;
                    case "ScreenDistance": ScreenDistance=Math.Clamp(m,.5f,6f); break;
                    case "ScreenY": ScreenY=Math.Clamp(m,-2f,2f); break;
                    case "Curvature": Curvature=Math.Clamp(m,0,1); break;
                    case "ScreenPixels": ScreenPixels=cm==0?0:Math.Clamp((int)cm,640,4096); break;

                    case "Width": Width = Math.Clamp(m,.6f,2.5f); break;
                    case "Distance": Distance = Math.Clamp(m,.6f,2f); break;
                    case "HudY": HudY = Math.Clamp(m,-.4f,.4f); break;
                    case "Reach": Reach = Math.Clamp(m,.20f,.60f); break;
                    case "Drop": Drop = Math.Clamp(m,.12f,.55f); break;
                    default:
                        for (int i=0;i<Seats.Length;i++)
                        {
                            string key=kv[0];
                            if (key.StartsWith(Seats[i],StringComparison.Ordinal)) key=key[Seats[i].Length..];
                            switch (key)
                            {
                                case "Height": _positions[i].Height=Math.Clamp(m,-.5f,.3f); break;
                                case "Right": _positions[i].Right=Math.Clamp(m,-.25f,.25f); break;
                                case "Forward": _positions[i].Forward=Math.Clamp(m,-.1f,.35f); break;
                            }
                        }
                        break;
                }
            }
        }
        catch (Exception ex) { Logging.Exception(ex); }
    }
}

internal sealed record CockpitFrame(Keen.VRage.Library.Mathematics.Matrix Inverse);
