using Keen.VRage.Library.Mathematics;
using OpenVRAPI;
using HaxVR.Client.Wrappers;
using Valve.VR;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace HaxVR.Client.Core.Render;

/// <summary>Render-thread-owned, room-anchored monitor for the ordinary game frame.</summary>
internal sealed class TheaterScreen : IDisposable
{
    private readonly VROverlay _overlay;
    private readonly bool _cockpit;
    private readonly MyTexture?[] _frames = new MyTexture?[2];
    private int _index;
    private readonly ViewPanel? _levels,_tools,_switches,_ship;
    private readonly MotionPanel? _motion;
    private void HideReadouts()
    {
        _levels?.Hide();
        _ship?.Hide();
        _switches?.Hide();
        _tools?.Hide();
        _motion?.Hide();
    }
    private readonly TheaterScaler _scaler=new();
    private MyTexture? _display;
    private bool _curved;
    private float Width=>_cockpit ? CockpitOptions.Current.Width : CockpitOptions.Current.ScreenWidth;
    private bool _hasFrame;
    private long _lastHud;
    private bool _placed;
    private Matrix _transform;
    private volatile TheaterPanel? _panel;
    internal TheaterPanel? Panel => _panel;

    internal void SetCursor(Vector2? cursor)
    {
        if (cursor is { } point && _panel is { } panel)
            _overlay.SetCursor(point, panel.Size);
        else
            _overlay.ClearCursor();
    }

    public MyTexture? Backdrop { get; private set; }

    public TheaterScreen(bool cockpit = false)
    {
        _cockpit = cockpit;
        // The flat screen is hidden every stereo frame. It must never reset the
        // cockpit toolbar's visibility or the mesh will alternate with the icons.
        if (cockpit)
        {
            _ship=new("ship");
            _levels=new("levels");
            _tools=new("toolbar");
            _switches=new("switches");
            _motion=new();
        }
        _overlay = cockpit ? new("haxvr.seated.hud", "SE2 Cockpit HUD") : new("haxvr.seated.screen", "Space Engineers 2");
        _overlay.SetFlag(cockpit ? VROverlayFlags.IsPremultiplied : VROverlayFlags.IgnoreTextureAlpha, true);
    }

    internal void PlaceHintAnchor(Matrix origin,Vector2I size)
    {
        // A hidden walking HUD has no captured UI frame to publish its geometry.
        Place(origin);
        if (_placed && (_panel==null || _panel.Size!=size))
            _panel=new TheaterPanel(_transform,size,Width,true,null,0);
    }

    internal void HideFreeHud()
    {
        // Keep the last panel geometry for grip hints with the HUD off.
        HideReadouts();
        _overlay.Hide();
        _hasFrame=false;
    }

    public void Hide()
    {
        _panel = null;
        HideReadouts();
        _overlay.Hide();
        _placed = false;
        _hasFrame = false;
    }

    private CockpitOptions? _placedOptions;
    private Matrix _origin;
    public void Place(Matrix origin)
    {
        var options=CockpitOptions.Current;
        if (_placed && ReferenceEquals(_placedOptions,options)) return;
        if (_placed) origin=_origin;
        else _origin=origin;
        _placedOptions=options;
        _panel=null;
        if (_curved && options.Curvature==0) _overlay.Curve(0);

        origin.Translation += origin.Forward * (_cockpit ? CockpitOptions.Current.Distance : CockpitOptions.Current.ScreenDistance);
        if (_cockpit)
            origin.Translation += origin.Up * CockpitOptions.Current.HudY;
        else
            origin.Translation += origin.Up * CockpitOptions.Current.ScreenY;
        _transform = origin;
        _placed = _overlay.SetWidth(Width) && _overlay.SetTransform(origin);
        _curved = _placed && !_cockpit && options.Curvature>0 && _overlay.Curve(options.Curvature);
    }

    public MyTexture BeginHud(MyCommandList commands, MyTexture source)
    {
        var size = source.Resolution;
        var copy = _frames[_index];
        if (copy == null || copy.Resolution != size)
        {
            copy?.Dispose();
            // An explicit zero alpha clear lets the cockpit show through the HUD.
            var colorType = HarmonyLib.AccessTools.Field(source.Instance.GetType(), "_d3dClearColor").FieldType;
            copy = Allocate($"CockpitHUD{_index}", size, Activator.CreateInstance(colorType));
            _frames[_index] = copy;
        }
        commands.ClearRenderTargetView(copy);
        return copy;
    }

    public void FinishHud(MyCommandList commands)
    {
        var hud=_frames[_index]!;
        commands.TransitionTo(hud,ResourceStates.PixelShaderResource);
        if (_placed && (ViewPanel.Active || ViewPanel.Mounted))
        {
            var size=hud.Resolution;
            var layout=ToolbarBounds.Current;
            var area=layout?.Tiles.ViewToolbar(size.X,size.Y,layout.Panel);
            var icons=ToolbarFrame.Icons(layout?.Tiles,size.X,size.Y);
            var strip=_tools!.Capture(commands,hud,_index,area!=null?icons:null);
            _motion?.Prepare(commands,_tools.Captured);
            var cabin=MarkerScope.Seated && !CockpitLayout.Passenger?ToggleBounds.Current:null;
            var suit=MarkerScope.Seated?cabin?.Suit:WalkingHud.Levels;
            var levels=_levels!.Capture(commands,hud,_index,suit?.ToggleMask(size.X,size.Y));
            var ship=_ship!.Capture(commands,hud,_index,cabin?.Ship?.ToggleMask(size.X,size.Y));
            var buttons=cabin?.Switches?.ToggleMask(size.X,size.Y);
            var switches=_switches!.Capture(commands,hud,_index,ViewPanel.External?buttons:null);
            // Copy every source before clearing any of the original regions.
            // Keep the original visible until the corresponding crop is live.
            _scaler.Mask(commands,hud,strip!=null && _motion?.Visible==true?area:null);
            _scaler.Mask(commands,hud,levels);
            _scaler.Mask(commands,hud,ship);
            _scaler.Mask(commands,hud,ViewPanel.Mounted && CockpitLayout.SwitchesVisible?buttons:switches);
            commands.TransitionTo(hud,ResourceStates.PixelShaderResource);
        }
        else HideReadouts();
        _hasFrame = _placed;
    }

    public void Capture(MyCommandList commands, MyTexture source)
    {
        if (!_placed)
            return;

        if (Backdrop == null)
        {
            Backdrop = Allocate("TheaterBackground", new Vector2I(64, 64));
            commands.ClearRenderTargetView(Backdrop);
            commands.TransitionTo(Backdrop, ResourceStates.PixelShaderResource);
        }

        var size = source.Resolution;
        var copy = _frames[_index];
        if (copy == null || copy.Resolution != size)
        {
            copy?.Dispose();
            copy = Allocate($"TheaterFrame{_index}", size);
            _frames[_index] = copy;
        }

        commands.CopyResource(copy.Instance, source.Instance);
        commands.TransitionTo(copy, ResourceStates.PixelShaderResource);
        _display=_scaler.Scale(commands,copy,_index);
        _hasFrame = true;
    }

    internal static MyTexture Allocate(string name, Vector2I size, object? clear = null)
    {
        DXGIFormatExtPatch.ForceFormat = true;
        try
        {
            return MyTexture.CreateRWResizableRenderTargetTexture(name, Format.R8G8B8A8_UNorm_SRgb,
                size, Format.R8G8B8A8_UNorm, 1, clear, null);
        }
        finally
        {
            DXGIFormatExtPatch.ForceFormat = false;
        }
    }

    public unsafe void Present(ID3D12CommandQueue queue, Matrix cockpitOrigin=default)
    {
        if (_cockpit && CockpitLayout.HideFreeHud(WalkingHud.Active,TheaterInputComponent.MenuVisible))
        {
            HideFreeHud();
            return;
        }
        if (!ViewPanel.Active && !ViewPanel.Mounted) HideReadouts();
        if (LiveSettings.Open && _cockpit)
        {
            _overlay.Hide();
            _hasFrame=false;
            return;
        }
        if (!_hasFrame)
        {
            if (_cockpit)
            {
                if (_panel!=null && Environment.TickCount64-_lastHud<175) return;
                _panel = null;
                HideReadouts();
                _overlay.Hide();
            }
            return;
        }

        _hasFrame = false;
        var data = new D3D12TextureData_t
        {
            m_pResource = (_cockpit ? _frames[_index]! : _display!).D3DResource.NativePointer,
            m_pCommandQueue = queue.NativePointer
        };
        var texture = new Texture_t
        {
            eType = ETextureType.DirectX12,
            eColorSpace = EColorSpace.Auto,
            handle = (IntPtr)(&data)
        };
        if (_overlay.SetTexture(ref texture))
        {
            bool hidden=_cockpit && !TheaterInputComponent.MenuVisible && !CockpitLayout.HudEnabled;
            if (hidden) _overlay.Hide();
            else _overlay.Show();
            // The physical switch strip stays available while the canopy HUD is off.
            if (_cockpit)
            {
                _levels?.Present(texture,data,cockpitOrigin);
                _ship?.Present(texture,data,cockpitOrigin);
                _switches?.Present(texture,data,cockpitOrigin);
                _tools?.Present(texture,data,cockpitOrigin);
                _motion?.Present(queue,cockpitOrigin);
                // Keep the native HUD and physical fallback until both layers work.
                if (_tools?.Visible==true && _motion?.Visible==true)
                {
                    ToolbarMirror.Visible=ViewPanel.Mounted;
                    ToolbarMirror.External=ViewPanel.External;
                }
                else
                {
                    _tools?.Hide();
                    _motion?.Hide();
                }
                _lastHud=Environment.TickCount64;
            }
            var size = _frames[_index]!.Resolution;
            if (_panel == null || _panel.Size != size)
                _panel = new TheaterPanel(_transform, size, Width, _cockpit, _curved?_overlay:null,
                    _curved?_placedOptions!.Curvature:0);
        }

        _index = (_index + 1) % _frames.Length;
    }

    public void Dispose()
    {
        _ship?.Dispose();
        _levels?.Dispose();
        _switches?.Dispose();
        _tools?.Dispose();
        _motion?.Dispose();
        _overlay.Dispose();
        _scaler.Dispose();
        foreach (var frame in _frames)
            frame?.Dispose();
        Backdrop?.Dispose();
    }
}
