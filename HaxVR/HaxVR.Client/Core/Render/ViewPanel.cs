using Keen.VRage.Library.Mathematics;
using HaxVR.Client.Wrappers;
using HaxVR.Simulation;
using Valve.VR;
using Rectangle = System.Drawing.Rectangle;

namespace HaxVR.Client.Core.Render;

// Use one native crop path for walking, external flight and physical panels.
// SE2 writes some fills with zero alpha. Apply opacity after sampling RGB.
internal sealed class ViewPanel(string key) : IDisposable
{
    internal static bool External=>MarkerScope.Seated && CockpitLayout.ThirdPerson;
    internal static bool Mounted=>MarkerScope.Seated && !CockpitLayout.ThirdPerson &&
        !CockpitLayout.Passenger && FlightDeck.Current!=null && !TheaterInputComponent.MenuVisible && !LiveSettings.Open;
    internal static bool Active=>StereoQuality.Stereo && (WalkingHud.Active || External)
        && CockpitLayout.HudEnabled && !TheaterInputComponent.MenuVisible && !LiveSettings.Open;
    internal static bool NativeSuitVisible;
    internal static bool Pinned=true;

    private readonly TheaterScaler _copy=new();
    private VROverlay? _panel,_zoom;
    private bool _zoomFailed,_zoomVisible;
    private MyTexture? _frame;
    internal bool Visible=>_visible;
    internal bool Captured=>_frame!=null;
    private bool _visible,_failed,_mounted,_capturedMounted;
    private Matrix _pose;
    private float _width,_aspect;
    private bool Tools=>key=="toolbar";

    internal Rectangle? Capture(MyCommandList commands,MyTexture source,int index,Rectangle? area)
    {
        _frame=null;
        _capturedMounted=Mounted;
        if (_failed || area==null ||
            (!Active && !(_capturedMounted && (Tools || CockpitLayout.HudEnabled)))) return null;
        var result=_copy.Scale(commands,source,index,area);
        if (ReferenceEquals(result,source)) return null;
        _frame=result;
        return _visible && _mounted==_capturedMounted ? area : null;
    }

    // Keep the bottom edge fixed below the forward axis in either reference frame.
    internal static Matrix FreePose(Matrix origin,bool pinned,float x,float y)
    {
        var pose=Matrix.Identity;
        pose.Translation=new Vector3(x*LowerHud.FreePitch,LowerHud.Bottom+(y+.5f)*LowerHud.FreePitch,-1);
        return pinned?pose*origin:pose;
    }

    // Use the same axes for the native icons, resources, lettering and pointer hits.
    internal static Matrix Pose(Matrix origin,bool mounted,float x,float y)
    {
        if (!mounted) return FreePose(origin,Pinned,x,y);
        var cabin=Cabin.For(CockpitLayout.Seat);
        var normal=cabin.PanelNormal(15);
        var right=cabin.StripRight;
        var up=Vector3.Cross(normal,right);
        var center=CockpitLayout.Location(15)+cabin.StripPitch*(right*(x+.5f)+up*y);
        return Matrix.CreateWorld(center,-normal,up)*origin;
    }

    internal static bool Position(VROverlay panel,Matrix pose,bool mounted) =>
        mounted || Pinned?panel.SetTransform(pose):panel.HeadLocked(pose.Translation.X,pose.Translation.Y);

    private bool Place(Matrix origin)
    {
        var size=_frame!.Resolution;
        float x=0,y=0,w=10,h=1;
        if (key=="switches")
        {
            w=LowerHud.Caption;
            h=w*size.Y/size.X;
            // Keep the space over the resources free for their magnified view.
            x=LowerHud.Half-w/2;
            y=LowerHud.RowY+(LowerHud.RowHeight+h)/2+LowerHud.Gap;
        }
        else if (!Tools)
        {
            bool pair=MarkerScope.Seated && !CockpitLayout.Passenger;
            w=LowerHud.BarWidth(pair);
            h=LowerHud.RowHeight;
            x=LowerHud.BarCenter(pair,key=="ship");
            y=LowerHud.RowY;
        }
        float span=w*LowerHud.Spacing(_capturedMounted),aspect=w/h*size.Y/size.X;
        var pose=Pose(origin,_capturedMounted,x,y);
        if (_visible && _mounted==_capturedMounted && _width==span && _aspect==aspect && _pose==pose) return true;
        if (!_panel!.SetWidth(span) || !_panel.TexelAspect(aspect) || !_panel.Opacity(LowerHud.Opacity) ||
            !Position(_panel,pose,_capturedMounted)) return false;
        _width=span;
        _aspect=aspect;
        _pose=pose;
        _mounted=_capturedMounted;
        return true;
    }

    private void Magnify(ref Texture_t texture,Matrix origin)
    {
        if (_zoomFailed) return;
        int group=key=="levels"?LowerHud.Suit:key=="ship"?LowerHud.Ship:0;
        if (group==0 || CockpitLayout.LevelHover!=group || !CockpitLayout.HudEnabled)
        {
            if (_zoomVisible) _zoom?.Hide();
            _zoomVisible=false;
            return;
        }
        try
        {
            if (_zoom==null)
            {
                _zoom=new VROverlay("haxvr.zoom."+key,"SE2 enlarged "+key);
                _zoom.SetFlag(VROverlayFlags.IgnoreTextureAlpha,true);
                _zoom.BringForward(240);
            }
            // Share the live texture, including SE2's real resource values and warning colours.
            var size=_frame!.Resolution;
            const float w=4.8f;
            float h=w*size.Y/size.X;
            var pose=Pose(origin,_mounted,-LowerHud.Half+w/2,
                LowerHud.RowY+(LowerHud.RowHeight+h)/2+LowerHud.Gap);
            _zoomVisible=_zoom.SetWidth(w*LowerHud.Spacing(_mounted)) && Position(_zoom,pose,_mounted) &&
                _zoom.SetTexture(ref texture) && _zoom.Show();
            if (!_zoomVisible) _zoom.Hide();
        }
        catch(Exception ex) { _zoom?.Hide(); _zoomFailed=true; Logging.Exception(ex); }
    }

    internal unsafe void Present(Texture_t texture,D3D12TextureData_t data,Matrix origin)
    {
        if (_frame==null || _failed || _capturedMounted!=Mounted || (!Active && !Mounted))
        { Hide(); return; }
        try
        {
            if (_panel==null)
            {
                _panel=new VROverlay("haxvr.view."+key,"SE2 "+key);
                _panel.SetFlag(VROverlayFlags.IgnoreTextureAlpha,true);
                _panel.BringForward(215);
            }
            data.m_pResource=_frame.D3DResource.NativePointer;
            texture.handle=(IntPtr)(&data);
            if (!Place(origin) || !_panel.SetTexture(ref texture) || !_panel.Show()) { Hide(); return; }
            _visible=true;
            Magnify(ref texture,origin);
            if (key=="levels") NativeSuitVisible=MarkerScope.Seated;
        }
        catch(Exception ex) { Hide(); _failed=true; Logging.Exception(ex); }
    }

    internal void Hide()
    {
        if (Tools) { ToolbarMirror.Visible=false; ToolbarMirror.External=false; }
        if (key=="levels") NativeSuitVisible=false;
        if (_zoomVisible) _zoom?.Hide();
        _zoomVisible=false;
        _panel?.Hide();
        _visible=false;
        _frame=null;
    }
    public void Dispose() { Hide(); _zoom?.Dispose(); _panel?.Dispose(); _copy.Dispose(); }
}
