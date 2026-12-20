using Keen.VRage.Library.Mathematics;
namespace HaxVR.Client.Core.Render;

// Local metres, relative to the block Head dummy. Measured from the stock LOD0
// grips, screen and side decal groups. Face offsets keep touch targets in front.
internal sealed record Cabin(string Name, Vector3 Left, Vector3 Right, Vector3 Exit,
    Vector3 Glass, float Tilt)
{
    private static readonly Cabin Fighter=new("FighterCockpit",
        new(-.37f,-.58f,-.327f),new(.37f,-.58f,-.327f),new(.477f,-.505f,-.207f),
        new(0,-.5045f,-.686f),.515f);
    private static readonly Cabin Compact=new("Cockpit",
        new(-.392f,-.378f,-.291f),new(.392f,-.378f,-.291f),new(.488f,-.355f,-.228f),
        new(0,-.3985f,-.5496f),.515f);
    private static readonly Cabin Flight=new("FlightSeat",
        new(-.386f,-.351f,-.257f),new(.385f,-.346f,-.295f),new(.435f,-.427f,-.234f),
        new(.379f,-.2825f,-.4845f),.62f);
    private static readonly Cabin Control=new("ControlSeat",
        new(-.426f,-.519f,-.270f),new(.426f,-.519f,-.270f),new(.469f,-.595f,-.207f),
        new(.0495f,-.5275f,-.7255f),.45f);
    private static readonly Cabin Fallback=new("Other",new(-.28f,-.4f,-.46f),new(.28f,-.4f,-.46f),
        new(.44f,-.35f,-.23f),new(0,-.285f,-.6f),.52f);
    internal static float Center(float seatX,float cameraX)
    {
        float dx=seatX-cameraX;
        return float.IsFinite(dx) && MathF.Abs(dx) is >.0005f and <.3f ? dx : 0;
    }

    internal static string FromMarker(Vector3 marker)
    {
        if (Vector3.Distance(marker,new(.125f,.125f,.09422f))<.005f) return Compact.Name;
        if (Vector3.Distance(marker,new(.125f,.275f,-.225f))<.005f) return Fighter.Name;
        // The passenger seat and flight seat share a seat marker. Require a definition for those.
        if (Vector3.Distance(marker,new(.125f,.43282f,-.06268f))<.005f) return Control.Name;
        return "Default";
    }

    internal static string Identify(Guid model,Guid definition,Vector3? seat,Vector3? head)
    {
        // The flight and passenger blocks can share the same Seat marker.
        // Prefer the authored model, then its Head marker over the seat component.
        switch (model.ToString("D"))
        {
            case "334678e7-ce0b-8b5e-8935-b4e731cec4e2": // SDK HaxVR cockpit
            case "ff31ff0e-dd46-418b-8120-a6f0cfc4e47c": return Fighter.Name;
            case "d995e172-50b9-464f-82f9-3f09bbc1fe87": return Compact.Name;
            case "c2dbc3fb-198f-4b71-b3c7-bb69f9d258ec": return Flight.Name;
            case "93524a87-56ad-4604-84e7-c568cea5552e": return Control.Name;
            case "96b0ffdc-3e90-4398-9bc0-443ddb7d94cb": return "Passenger";
        }
        if (seat is { } s && head is { } h && Vector3.Distance(s,new(.125f,.24f,-.216f))<.005f)
        {
            if (Vector3.Distance(h,new(.125f,.585f,.099f))<.005f) return Flight.Name;
            if (Vector3.Distance(h,new(.075f,.585f,.15f))<.005f) return "Passenger";
        }
        return definition.ToString("D") switch {
            "4d4d6cfa-7c63-4d7b-a643-10b48159a5f3"=>Fighter.Name,
            "76ecaeb5-d6d3-404c-addc-ec3bbae3ac69"=>Compact.Name,
            "5f07b239-cc5f-40d3-a135-3b65db267e2a"=>Flight.Name,
            "ac78e060-eede-4ab4-8830-1d955fb7bd51"=>Control.Name,
            "ed490151-d0bd-482e-b5d8-d942fe467f4f"=>"Passenger",
            _=>seat is { } p && FromMarker(p)!="Default" ? FromMarker(p) : "Passenger"
        };
    }

    internal static Cabin For(string key)=>key switch
    {
        "FighterCockpit"=>Fighter,"Cockpit"=>Compact,"ControlSeat"=>Control,"FlightSeat"=>Flight,_=>Fallback
    };

    internal float EyeLift=>this==Compact || this==Flight?.10f:0f;
    internal float DisplayWidth=>this==Flight?.144f:this==Control?.589f:.410f;
    internal float DisplayHeight=>this==Flight?.0627f:this==Control?.3255f:.2194f;
    internal float DisplayAspect=>DisplayWidth/DisplayHeight;
    internal Vector3 DisplayNormal=>Vector3.Normalize(this==Flight ? new Vector3(-.246f,.414f,.876f) :
        this==Control ? new Vector3(0,.303f,.119f) : new Vector3(0,.108f,.191f));
    internal Vector3 DisplayRight=>Vector3.Normalize(Vector3.Cross(Vector3.Up,DisplayNormal));
    internal Vector3 DisplayUp=>Vector3.Cross(DisplayNormal,DisplayRight);
    internal Vector3 DisplayCenter=>Glass+DisplayNormal*.003f;
    internal Vector3 PanelNormal(int id)
    {
        if (id==0 || id==8) return Vector3.Normalize(new Vector3(id==0?1f:-1f,.36f,.12f));
        if (id is 9 or 10 or 28) return PanelNormal(15);
        if (this==Flight)
        {
            if (id is >=11 and <=19) return new Vector3(0,MathF.Sin(Tilt),MathF.Cos(Tilt));
            return id is 24 or 25 ? Vector3.Normalize(new Vector3(0,.72f,.7f)):Vector3.Up;
        }
        if (this==Control)
            return id is >=20 and <=23 or >=1 and <=5 ? Vector3.Up:Vector3.Normalize(new Vector3(0,.89f,.45f));
        return new Vector3(0,MathF.Sin(Tilt),MathF.Cos(Tilt));
    }
    internal Vector3 StripRight=>Vector3.Right;
    internal float StripPitch=>LowerHud.Pitch;
    internal float IconSize(int i)=>i is 9 or 10 ? StripPitch*.58f : i is >=11 and <20 ? StripPitch*.74f : i is 0 or 8 ? .029f : .017f;

    internal Vector3 Point(int i)
    {
        if (i==0 || i==8) return new Vector3(i==0?-Exit.X:Exit.X,Exit.Y,Exit.Z);
        if (i==6 || i==7)
        {
            if (this==Fallback)
            {
                var cfg=CockpitOptions.Current;
                return new Vector3(i==6?-.26f:.26f,-cfg.Drop,-cfg.Reach)+CockpitLayout.BaseOffset;
            }
            return i==6?Left:Right;
        }
        // Twelve contacts, centred between slots five and six.
        if (i is 9 or 10 or 28) return Point(15)+StripRight*((i==9?-5f:i==28?5f:6f)*StripPitch);
        if (i is >=11 and <=19)
        {
            var center=this==Fighter?new Vector3(0,-.647f,-.598f):
                this==Compact?new Vector3(0,-.519f,-.473f):
                // Between the armrests, clear of the flight seat's right-hand display.
                this==Flight?new Vector3(0,-.295f,-.525f):
                new Vector3(0,-.589f,-.508f);
            var normal=PanelNormal(15);
            float lift=this==Fighter?.022f:this==Control?-.00161f:0;
            return center+StripRight*((i-15.5f)*StripPitch)+normal*.012f+Vector3.Cross(normal,StripRight)*lift;
        }
        if (this==Compact) return i switch {
            >=20 and <=23=>new(-.434f+(i-20)*.027f,-.460f,-.513f),
            1 or 2 or 3=>new(.345f+(i-1)*.027f,-.460f,-.511f),
            4=>new(.425f,-.460f,-.511f),5=>new(.452f,-.460f,-.511f),
            24=>new(-.297f,-.528f,-.475f),25=>new(.261f,-.506f,-.485f),
            26=>new(-.256f,-.528f,-.475f),27=>new(.282f,-.532f,-.471f),
            _=>Glass
        };
        if (this==Flight) return i switch {
            20=>new(-.419f,-.414f,-.412f),21=>new(-.441f,-.414f,-.412f),
            22=>new(-.401f,-.414f,-.195f),23=>new(-.401f,-.414f,-.226f),
            1=>new(.327f,-.414f,-.414f),2=>new(.354f,-.414f,-.414f),
            3=>new(.382f,-.414f,-.414f),4=>new(.416f,-.414f,-.414f),
            5=>new(-.370f,-.414f,-.413f),
            24=>new(.422f,-.393f,-.453f),25=>new(.425f,-.374f,-.469f),
            26=>new(-.344f,-.414f,-.413f),27=>new(-.320f,-.414f,-.413f),
            _=>Glass
        };
        if (this==Control) return i switch {
            >=20 and <=23=>new(-.605f+(i-20)*.022f,-.618f,-.438f-(i-20)*.022f),
            >=1 and <=5=>new(.48f+(i-1)*.025f,-.618f,-.573f+(i-1)*.025f),
            24 or 25=>new(i==24?-.237f:.241f,-.589f,-.510f),
            26 or 27=>new(i==26?-.291f:.294f,-.589f,-.510f),
            _=>Glass
        };
        return i switch {
            >=20 and <=23=>new(-.316f+(i-21.5f)*.026f,-.622f,-.594f),
            24=>new(-.222f,-.640f,-.605f),25=>new(.222f,-.640f,-.605f),
            26=>new(-.200f,-.640f,-.605f),27=>new(.200f,-.640f,-.605f),
            1 or 2 or 3=>new(.316f+(i-2)*.031f,-.622f,-.594f),
            4=>new(-.072f,-.665f,-.55f),5=>new(.057f,-.647f,-.576f),
            _=>Glass
        };
    }
}

// Possession and restoration of a saved camera can complete in either order.
internal sealed class SeatCameraEntry
{
    private static int _manual;
    internal static void ManualView() => System.Threading.Interlocked.Increment(ref _manual);
    private readonly int _initialManual=System.Threading.Volatile.Read(ref _manual);
    private readonly long _start;
    private int _confirmed, _attempts;
    internal bool CanAlign => _confirmed>=2;
    private long _retry;
    internal bool Done { get; private set; }

    internal SeatCameraEntry(long now) => _start=now;

    internal bool Request(long now,bool observed,bool first,bool external)
    {
        if (Done || System.Threading.Volatile.Read(ref _manual)!=_initialManual || now-_start>2500)
        {
            Done=true;
            return false;
        }
        if (observed && first)
        {
            Done=++_confirmed>=3 && now-_start>=300;
            return false;
        }
        _confirmed=0;
        // Preselect the seat once. Retry only for a confirmed external seat camera.
        if (_attempts>=5 || (_attempts>0 && (!observed || !external || now<_retry))) return false;
        if (observed && !external) return false;
        _attempts++;
        _retry=now+80;
        return true;
    }
}

// One immutable snapshot for both eyes. A temporary change belongs only to this seat
// or this stretch on foot. Repeated session updates preserve it without allocating.
internal sealed record VrView(object? Occupant=null,bool DefaultVR=false,bool Temporary=false)
{
    internal static readonly object Walking=new();
    internal bool OnFoot=>ReferenceEquals(Occupant,Walking);
    internal bool Seated=>Occupant!=null && !OnFoot;
    internal bool Stereo=>Occupant!=null && (DefaultVR ^ Temporary);

    internal VrView Update(object? seat,bool walking,bool walkVR,bool seatedVR)
    {
        var next=walking?Walking:seat;
        bool preference=walking?walkVR:seat!=null && seatedVR;
        return ReferenceEquals(next,Occupant) && preference==DefaultVR ? this : new(next,preference);
    }

    internal VrView Toggle()=>Occupant==null ? this : this with { Temporary=!Temporary };
}

internal sealed class CenterRequest
{
    private bool _pending=true;

    internal bool Consume(bool ready,bool requested)
    {
        _pending|=requested;
        if (!ready || !_pending) return false;
        _pending=false;
        return true;
    }
}
