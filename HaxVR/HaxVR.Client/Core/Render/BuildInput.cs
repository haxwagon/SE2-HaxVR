namespace HaxVR.Client.Core.Render;

// Route controls only while SE2 has a block preview or paint tool active.
// Ownership of an already-held control cannot change with the grip.
internal sealed class BuildInput
{
    internal enum Mode { Normal, Blocks, Paint, Clipboard }
    internal enum Command { None, Copy, Paste, Blueprints, Cancel, Capture }
    [Flags] internal enum Group { None=0, Pad=1, Roll=2, Look=4, A=8, X=16, Y=32, B=64, Camera=128, Clipboard=A|B|X|Y|Camera, BlockKeys=Pad|Roll|Look|A|X|Y, All=255 }
    internal readonly record struct State(Group Reserved,int Pitch,int Yaw,int Roll,int Distance,
        int Variant,bool Palette,bool Symmetry,bool Setup,int Color,Command Action=Command.None)
    {
        internal bool Owns(Group group)=>(Reserved & group)!=0;
    }

    private Mode _mode;
    private Group _previous,_blocked;
    private int _stickX,_stickY;
    private long _nextStep;
    private bool _padHeld;

    internal void Reset()
    {
        _mode=Mode.Normal;
        _previous=Group.None;
        _blocked=Group.All;
        _stickX=_stickY=0;
        _padHeld=false;
    }

    private static Group Uses(Mode mode)=>mode switch {
        Mode.Blocks=>Group.BlockKeys, Mode.Paint=>Group.Pad|Group.A,
        Mode.Clipboard=>Group.Clipboard, _=>Group.None
    };

    internal State Sample(Mode mode,bool up,bool down,bool left,bool right,bool lb,bool rb,
        bool a,bool x,bool y,float sx,float sy,long now,bool b=false,bool camera=false)
    {
        bool pad=up||down||left||right;
        float magnitude=Math.Max(Math.Abs(sx),Math.Abs(sy));
        // PilotPad.Read has applied the radial dead zone. Keep ownership
        // until both filtered axes are zero, even inside the flick reset band.
        Group held=(pad?Group.Pad:0)|(lb||rb?Group.Roll:0)|(magnitude>0?Group.Look:0)|
            (a?Group.A:0)|(x?Group.X:0)|(y?Group.Y:0)|(b?Group.B:0)|(camera?Group.Camera:0);
        Group used=Uses(mode);
        if (_mode!=mode)
        {
            _blocked|=_previous & (Uses(_mode)|used);
            _mode=mode;
            _stickX=_stickY=0;
        }
        _blocked&=held;
        Group fresh=held & ~_previous;
        _previous=held;
        bool padPress=pad && !_padHeld;
        _padHeld=pad;
        Group allowed=used & ~_blocked;
        if (mode==Mode.Clipboard)
        {
            // Only a fresh, unambiguous button press can start a command.
            Group chord=held & Group.Clipboard;
            var command=(chord & fresh & allowed)!=chord?Command.None:chord switch {
                Group.X=>Command.Copy,Group.A=>Command.Paste,Group.Y=>Command.Blueprints,
                Group.B=>Command.Cancel,Group.Camera=>Command.Capture,_=>Command.None
            };
            return new(used|_blocked,0,0,0,0,0,false,false,false,0,command);
        }
        int dx=left==right||up||down ? 0 : left?-1:1;
        int dy=up==down||left||right ? 0 : up?-1:1;
        bool pitchYaw=mode==Mode.Blocks && (allowed & Group.Pad)!=0;
        int roll=(allowed & Group.Roll)==0 || lb==rb?0:lb?1:-1;
        int color=mode==Mode.Paint && padPress && (allowed & Group.Pad)!=0 ? dx : 0;

        // One variant per horizontal flick. Hold vertically for repeated
        // distance steps. Recenter before changing axes or reversing direction.
        int variant=0,distance=0;
        if (magnitude<=.25f) _stickX=_stickY=0;
        else if ((allowed & Group.Look)!=0 && magnitude>=.62f)
        {
            if (_stickX==0 && _stickY==0)
            {
                if (Math.Abs(sx)>Math.Abs(sy)+.10f) variant=_stickX=Math.Sign(sx);
                else if (Math.Abs(sy)>Math.Abs(sx)+.10f)
                {
                    distance=_stickY=Math.Sign(sy);
                    _nextStep=now+380;
                }
            }
            else if (_stickY*sy>=.62f && now>=_nextStep)
            {
                distance=_stickY;
                _nextStep=now+125;
            }
        }
        return new(used|_blocked,pitchYaw?dy:0,pitchYaw?dx:0,roll,distance,variant,
            (allowed & held & Group.A)!=0,(allowed & fresh & Group.X)!=0,(allowed & fresh & Group.Y)!=0,color);
    }
}
