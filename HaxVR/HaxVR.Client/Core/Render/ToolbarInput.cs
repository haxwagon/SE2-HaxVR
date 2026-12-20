namespace HaxVR.Client.Core.Render;

// The left trigger selects a layer. It never schedules an action on its own.
internal sealed class ToolbarInput
{
    internal enum Shortcut { None,Lights,Dampeners,NightVision,Park }
    internal readonly record struct Keys(int Page,int Tile,Shortcut Action=Shortcut.None);
    private bool _down;
    internal void Reset()=>_down=true;

    internal Keys Sample(bool layer,bool up,bool down,bool left,bool right,bool flying)
    {
        bool pressed=up || down || left || right;
        bool edge=pressed && !_down;
        _down=pressed;
        if (!edge) return default;
        // SE2's signed wheel actions use positive for previous and negative for next.
        if (up!=down && !left && !right)
        {
            if (!layer) return new(up?1:-1,0);
            return flying ? new(0,0,up?Shortcut.NightVision:Shortcut.Park) : default;
        }
        if (left==right || up || down) return default;
        return layer ? new(0,0,left?Shortcut.Lights:Shortcut.Dampeners) : new(0,left?1:-1);
    }
}

// Sample the layer only when the right trigger first goes down. A held trigger
// cannot cross an input context or change from removing to placing a block.
internal sealed class ToolInput
{
    internal enum Action { None, Primary, Secondary }
    private bool _ready;
    private Action _action;
    internal void Reset() { _ready=false; _action=Action.None; }

    internal Action Sample(bool enabled,bool right,bool layer)
    {
        if (!enabled) Reset();
        else if (!right) { _ready=true; _action=Action.None; }
        else if (_ready)
        {
            _ready=false;
            _action=layer?Action.Secondary:Action.Primary;
        }
        return _action;
    }
}

// Once a pointing finger starts a click it owns that press until release.
internal sealed class LeftTrigger
{
    private bool _down,_pointer;
    internal void Reset() { _down=_pointer=false; }
    internal bool IsLayer(bool down,bool pointing)
    {
        if (down && !_down) _pointer=pointing;
        _down=down;
        return down && !_pointer;
    }
}

// The modifier must already be down when the second button is pressed.
// A newly activated context must see a release before accepting a shortcut.
internal sealed class LayerClick
{
    private bool _ready;
    internal bool PlainHeld { get; private set; }
    internal void Reset()=>_ready=PlainHeld=false;
    internal bool Sample(bool layer,bool button)
    {
        // Releasing LT first must not convert a shortcut into a plain press.
        if (!button) PlainHeld=false;
        else if (_ready) PlainHeld=!layer;
        bool clicked=layer && button && _ready;
        _ready=!button;
        return clicked;
    }
}

// Opening a palette or dialog must not also click it. Each source must
// have been released in the menu before it can start or prolong a drag.
internal sealed class MenuButton
{
    private bool _ready;
    internal bool Held { get; private set; }
    internal void Reset()=>_ready=Held=false;
    internal bool Pressed(bool down,bool allowed=true)
    {
        if (!down) { _ready=true; Held=false; return false; }
        if (!_ready) return false;
        _ready=false;
        Held=allowed;
        return Held;
    }
}

internal sealed class MenuNavigation
{
    internal readonly record struct State(int Tab,int Wheel,bool Ten,bool Hundred);
    private bool _tabReady,_wheelReady,_tenReady,_hundredReady;
    private long _next;
    private int _direction;

    internal void Reset()
    {
        _tabReady=_wheelReady=_tenReady=_hundredReady=false;
        _direction=0;
    }

    internal State Sample(bool lb,bool rb,float vertical,bool x,bool y,bool dragging,long now)
    {
        int tab=_tabReady && lb!=rb && !dragging ? (rb?1:-1) : 0;
        _tabReady=!lb && !rb;
        if (!x) _tenReady=true;
        if (!y) _hundredReady=true;
        int tick=0;
        var amount=Math.Abs(vertical);
        if (amount<=.25f) { _wheelReady=true; _direction=0; }
        else if (_wheelReady && amount>=.54f)
        {
            int sign=Math.Sign(vertical);
            if (_direction==0 || (_direction==sign && now>=_next))
            {
                tick=sign;
                _next=now+(_direction==0?310:amount>.83f?80:160);
                _direction=sign;
            }
        }
        return new(tab,tick,x && _tenReady,y && _hundredReady);
    }
}

// Suppress held buttons after changing contexts. A keeps the layer it had
// at press time, so releasing LT first never starts an ascent.
internal sealed class FaceButtons
{
    internal readonly record struct State(bool PlainA,bool LayerA,bool HoldB,bool HoldX);
    private bool _aReady,_bReady,_xReady,_plainA;

    internal void Reset()=>_aReady=_bReady=_xReady=_plainA=false;

    internal State Sample(bool a,bool b,bool x,bool layer)
    {
        if (!b) _bReady=true;
        if (!x) _xReady=true;
        if (!a) { _aReady=true; _plainA=false; }
        bool jetpack=false;
        if (a && _aReady)
        {
            _aReady=false;
            _plainA=!layer;
            jetpack=layer;
        }
        return new(_plainA,jetpack,b && _bReady,x && _xReady);
    }
}

internal static class FlightAxes
{
    // Each directional action receives one half of the axis. Shape the
    // response after the dead zone so its physical width stays constant.
    internal static float Scale(float amount,bool progressive)
    {
        float x=Math.Clamp((amount-.14f)/.86f,0f,1f);
        return progressive?x*(.5f+.5f*x):x;
    }

    internal static float Roll(float wrist,bool lb,bool rb)
        =>lb==rb?wrist:lb?-1f:1f;

    internal static float Lift(float throttle,bool leftHeld,bool a,bool x)
    {
        if (leftHeld) return throttle;
        if (a==x) return 0;
        return a?1f:-1f;
    }
}