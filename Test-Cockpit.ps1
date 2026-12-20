$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot 'HaxVR\HaxVR.Client\Core\Render'
$layout=Get-Content -Raw -LiteralPath (Join-Path $dir 'CockpitLayout.cs')
$cabin=Get-Content -Raw -LiteralPath (Join-Path $dir 'Cabin.cs')
$stub=@'
#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Globalization;
using MatrixD=System.Numerics.Matrix4x4;
using System.Threading;
namespace HaxVR.Client.Core.Render;
internal record InputActionDefinition(string Name);
internal class CockpitInputHandlerDefinition {
 public InputActionDefinition Interact=new("exit"), ToggleLights=new("light"), ToggleDampeners=new("damp"), ToggleParkingBrakes=new("park"), ToggleNightVision=new("nv"), TogglePower=new("power");
}
internal static class ButtonSound { public static int Clicks; public static void Click()=>Clicks++; }
internal class PilotHand {
 public int Aimed=-1;
 public Vector3 Previous,PreviousAim,Tip,AimTip,PointDirection= -Vector3.UnitZ;
 public bool Valid=true,Held=false,TriggerEdge=false,TriggerDown=false,Down=true;
 public float[] Curl=new float[5];
 public void Buzz(ulong unused) {}
}
internal class CockpitOptions {
 public static CockpitOptions Current=new();
 public float Distance=1.15f,HudY=-.05f;
 public CockpitOptions Position(string _) => this;
 public float Reach=.34f,Drop=.30f,Right=0,Forward=.12f,Height=-.1f;
}
internal enum GridParkingState { Idle,CanPark,IsParked }
internal class Brake { public bool IsParkingControlEnabled=true,IsParked,CanPark; }
internal sealed class MagneticBlockComponent:Brake { public bool AutoLock; }
internal sealed class CubeGridComponent { public GridParkingState ParkingState; public List<Brake> ParkingBrakes=new(); }
internal static class Logging {
 public static void Info(string _) {}
 public static void Exception(Exception ex)=>throw ex;
}
internal record struct ColorSRGB(byte R,byte G,byte B,byte A);
internal static class ToolbarMirror { internal static bool Visible; internal static int Level(PilotHand hand)=>hand.Aimed==99?1:0; internal static int Point(PilotHand hand)=>hand.Aimed; }
internal sealed class MeshBuilder
{
    public int Triangles,White,Glow;
    public Vector3 First;
    public readonly List<(Vector3 Point,ColorSRGB Color)> Vertices=new();
    public void AddTriangle(Vector3 a,Vector3 b,Vector3 c,ColorSRGB ink,bool z)
    {
        if (!float.IsFinite((a+b+c).LengthSquared())) throw new Exception("invalid HUD triangle");
        if (Triangles++==0) First=a;
        Vertices.Add((a,ink)); Vertices.Add((b,ink)); Vertices.Add((c,ink));
        if (ink.R==252) White++;
        if (ink.R==66) Glow++;
    }
    public void AddTriangle(Vector3 a,ColorSRGB ink,Vector3 b,ColorSRGB _,Vector3 c,ColorSRGB __,bool z)
        => AddTriangle(a,b,c,ink,z);
}
internal sealed partial class PilotModel
{
    private MeshBuilder _mesh=new();
    private MatrixD _toWorld=MatrixD.Identity;
    private Vector3 World(Vector3 p)=>Vector3.Transform(p,_toWorld);
    internal static void Inspect(Cabin c,Action<bool,string> check)
    {
        var model=new PilotModel();
        foreach(bool power in new[]{false,true}) {
            model._mesh=new();
            for (int i=0;i<=27;i++) {
                if (i==6 || i==7) continue;
                int before=model._mesh.Triangles;
                model.Symbol(c.Point(i),i,i==24,i==4,power,c);
                check(model._mesh.Triangles>before+64,"missing icon "+i);
            }
            check(power==(model._mesh.Glow>0) && power==(model._mesh.White>0),"powered halo");
        }
        model._mesh=new();
        model.ToolbarLabel(c.Point(15),c,"SELECTED TOOL",false);
        check(model._mesh.Triangles>4,"small toolbar caption");
        foreach(var (point,_) in model._mesh.Vertices)
        {
            var delta=point-c.Point(15);
            float height=Vector3.Dot(delta,Vector3.Cross(c.PanelNormal(15),c.StripRight))/c.StripPitch;
            if (height<.75f || height>1.3f) throw new Exception("caption placement");
        }
        model._mesh=new();
        check(c.StripPitch==.030f,"30 mm pitch");
        ToolbarMirror.Visible=true;
        for(int i=11;i<=19;i++)
        foreach(bool selected in new[]{false,true})
        foreach(bool hover in new[]{false,true}) {
            model._mesh=new();
            var pos=c.Point(i);
            var up=Vector3.Cross(c.PanelNormal(i),c.StripRight);
            model.Symbol(pos,i,hover,selected,false,c);
            bool cyan=false,amber=false;
            foreach(var (point,color) in model._mesh.Vertices) {
                var d=point-pos;
                float y=Vector3.Dot(d,up)/c.StripPitch;
                if (Math.Abs(Vector3.Dot(d,c.StripRight))>=c.StripPitch*.5f) throw new Exception("marker crosses slots");
                if(color==Cyan) { cyan=true; if(y>=-.5f) throw new Exception("selection covered by icon"); }
                if(color==Amber) { amber=true; if(y<=.5f) throw new Exception("hover covered by icon"); }
            }
            check(cyan==selected && amber==hover,"toolbar selection independent of hover");
        }
        ToolbarMirror.Visible=false;
        var cue=FlightCue.From(new(0,0,-100),new(0,-9.81f,0),1500);
        model._mesh=new();
        model.DrawFlightHud(MatrixD.Identity,cue);
        var a=model._mesh;
        check(a.Triangles>0,"HUD drawn");
        model._mesh=new();
        model._toWorld=MatrixD.CreateRotationY(.6f);
        model.DrawFlightHud(MatrixD.Identity,cue);
        check(model._mesh.First==a.First && model._toWorld==MatrixD.CreateRotationY(.6f),"HUD remains fixed across head turns");
        model._mesh=new();
        model.DrawFlightHud(MatrixD.CreateTranslation(2,0,0),cue);
        check(Math.Abs(model._mesh.First.X-a.First.X-2)<.0001f,"HUD follows seat");
        model._mesh=new();
        model.DrawFlightHud(MatrixD.Identity,FlightCue.From(Vector3.Zero,Vector3.Zero,null));
        check(model._mesh.Triangles==0,"no speed label at rest in space");
        model.DrawFlightHud(MatrixD.Identity,cue,true);
        check(model._mesh.Triangles>0 && model._mesh.Triangles<a.Triangles,"external vector without ladder");
        var forward=model._mesh.Triangles;
        model._mesh=new();
        model.DrawFlightHud(MatrixD.Identity,FlightCue.From(new(0,0,-150),Vector3.Zero,null));
        check(model._mesh.Triangles==forward,"speed adds no extra text");
        model._mesh=new();
        model.DrawFlightHud(MatrixD.Identity,FlightCue.From(new(0,0,3),Vector3.Zero,null),true);
        check(model._mesh.Vertices.Exists(v=>v.Color==Amber),"reverse arrow amber");
        var reverse=model._mesh.Triangles;
        model._mesh=new();
        model.DrawFlightHud(MatrixD.Identity,FlightCue.From(new(0,0,3),Vector3.Zero,null));
        check(model._mesh.Triangles==reverse,"reverse adds no text");
    }
}
public static class SwitchChecks {
 public static string Run(){
    int n=0;
    void Check(bool ok,string message) { if(!ok) throw new Exception(message); n++; }
    var nav=new MenuNavigation();
    Check(nav.Sample(true,false,1,true,true,false,0)==default,"menu ignores inputs held at entry");
    nav.Sample(false,false,0,false,false,false,1);
    Check(nav.Sample(true,false,0,false,false,false,2).Tab==-1,"LB previous tab");
    Check(nav.Sample(true,false,0,false,false,false,3).Tab==0,"holding LB cannot skip tabs");
    nav.Sample(false,false,0,false,false,false,4);
    Check(nav.Sample(false,true,0,false,false,false,5).Tab==1,"RB next tab");
    nav.Sample(false,false,0,false,false,false,6);
    Check(nav.Sample(true,false,0,false,false,true,7).Tab==0,"drag cannot switch tabs");
    Check(nav.Sample(true,false,0,false,false,false,8).Tab==0,"finishing drag does not change tabs");
    Check(nav.Sample(false,false,.4f,true,true,false,9)==new MenuNavigation.State(0,0,true,true),"10 and 100 transfer modifiers");
    Check(nav.Sample(false,false,1,false,false,false,10).Wheel==1,"scroll up");
    Check(nav.Sample(false,false,1,false,false,false,300).Wheel==0,"scroll initial delay");
    Check(nav.Sample(false,false,1,false,false,false,320).Wheel==1,"scroll repeat");
    Check(nav.Sample(false,false,1,false,false,false,400).Wheel==1,"full tilt fast scroll");
    nav.Sample(false,false,0,false,false,false,410);
    Check(nav.Sample(false,false,-.6f,false,false,false,415).Wheel==-1,"scroll down");
    nav.Reset();
    Check(nav.Sample(false,true,1,true,true,false,880)==default,"fresh menu reset");
    var shortcuts=new BuildInput();
    BuildInput.State Clip(BuildInput.Group g,BuildInput.Mode m=BuildInput.Mode.Clipboard) =>
        shortcuts.Sample(m,false,false,false,false,false,false,g.HasFlag(BuildInput.Group.A),g.HasFlag(BuildInput.Group.X),
            g.HasFlag(BuildInput.Group.Y),0,0,0,g.HasFlag(BuildInput.Group.B),g.HasFlag(BuildInput.Group.Camera));
    foreach(var (group,command) in new[]{
        (BuildInput.Group.A,BuildInput.Command.Paste),(BuildInput.Group.X,BuildInput.Command.Copy),
        (BuildInput.Group.Y,BuildInput.Command.Blueprints),(BuildInput.Group.B,BuildInput.Command.Cancel),
        (BuildInput.Group.Camera,BuildInput.Command.Capture)}) {
        shortcuts.Reset();
        Check(Clip(group).Action==BuildInput.Command.None,"suppress held command after menu");
        Clip(0);
        var pressed=Clip(group);
        Check(pressed.Action==command && pressed.Owns(group) && !pressed.Palette && !pressed.Symmetry && !pressed.Setup,"one clipboard command");
        Check(Clip(group).Action==BuildInput.Command.None,"no repeated command");
        Check(Clip(group,BuildInput.Mode.Normal).Owns(group),"clipboard release cannot trigger gameplay");
        Clip(0,BuildInput.Mode.Normal);
        Clip(group,BuildInput.Mode.Normal);
        Check(Clip(group).Action==BuildInput.Command.None,"grip must precede command");
    }
    Clip(0);
    Check(Clip(BuildInput.Group.X|BuildInput.Group.A).Action==BuildInput.Command.None,"two shortcuts do nothing");
    Check(MathF.Abs(GripReminder.CardWidth(3.3f,1.4f,false)-.66f)<.001f,"flat hint fits ultrawide");
    Check(GripReminder.CardWidth(3.3f,1f,false)<=.48f,"flat hint height limited");
    Check(GripReminder.CardWidth(1f,1f,true)==.345f,"walking HUD size unchanged");
    var cardImage=new uint[GripReminder.Width*GripReminder.Height*4];
    var stripImage=new uint[GripReminder.Span*GripReminder.Height];
    foreach(bool rightSide in new[]{false,true})
    {
        GripReminder.Draw(rightSide?GripReminder.Page.Clipboard:GripReminder.Page.Build,cardImage);
        GripReminder.PlaceCard(cardImage,stripImage,rightSide,.2f);
        int row=GripReminder.Height/2*GripReminder.Span;
        int sideOffset=GripReminder.Span/5;
        Check(stripImage[row+(rightSide?GripReminder.Span-sideOffset:sideOffset)]!=0,"hint on selected arc");
        Check(stripImage[row+(rightSide?sideOffset:GripReminder.Span-sideOffset)]==0,"opposite side transparent");
        Check(stripImage[row+GripReminder.Span/2]==0,"center clear");
    }
    var reminder=new GripReminder();
    GripReminder.View Hint(long when,bool l=false,bool r=false,bool lt=false,BuildInput.Mode mode=BuildInput.Mode.Normal)
        =>reminder.Sample(mode,l,r,lt,when);
    Check(Hint(0)==default,"no unsolicited guide");
    Check(Hint(1,l:true).Card==GripReminder.Page.SelectBlock,"left grip with no tool");
    Check(Hint(2,l:true,mode:BuildInput.Mode.Blocks).Card==GripReminder.Page.Build,"live block hints");
    Check(Hint(3,l:true,mode:BuildInput.Mode.Paint).Card==GripReminder.Page.Paint,"paint hints");
    Check(Hint(4,l:true,r:true).Card==GripReminder.Page.Clipboard,"right grip takes priority");
    Check(Hint(5,r:true,lt:true).Card==GripReminder.Page.Layer,"LT takes priority");
    Check(Hint(6,r:true).Card==GripReminder.Page.Clipboard,"remaining grip keeps hints");
    Check(Hint(10)==new GripReminder.View(GripReminder.Page.Normal,true,1),"release shows normal on same side");
    Check(Hint(510).Alpha==1 && Hint(760).Alpha==.5f,"half second plus half second fade");
    Check(Hint(761,l:true).Alpha==1 && !Hint(762,l:true).Right,"regrip interrupts fade");
    Hint(763);
    float prior=1;
    for(int ms=500;ms<1000;ms+=10) {
        var v=Hint(763+ms);
        Check(v.Card==GripReminder.Page.Normal && v.Alpha>0 && v.Alpha<=prior,"smooth reminder fade");
        prior=v.Alpha;
    }
    Check(Hint(1763)==default,"fade ends");
    Hint(5000,l:true); reminder.Reset();
    Check(Hint(5001)==default,"seat or menu suppresses reminder");
    var hintPixels=new uint[GripReminder.Width*GripReminder.Height*4];
    foreach(var card in Enum.GetValues<GripReminder.Page>()) {
        GripReminder.Draw(card,hintPixels);
        if(card==GripReminder.Page.Hidden) continue;
        var lines=GripReminder.Cards[(int)card];
        if(lines[0]=="LEFT TRIGGER") Check(lines[^2]=="VIEW" && lines[^1]=="TOGGLE VR","VR toggle reminder");
        Check(lines.Length%2==1 && lines.Length<=17 && lines[0].Length<=29,"hint row count and title");
        for(int k=1;k<lines.Length;k++) Check(lines[k].Length<=(k%2==1?14:20),"hint column width "+lines[k]);
        Check(Array.Exists(hintPixels,p=>p==0xfff8d755) && Array.Exists(hintPixels,p=>p==0xfff8f3e8),"guide controls and actions");
    }
    var menuButton=new MenuButton();
    Check(!menuButton.Pressed(true) && !menuButton.Held,"palette button held on entry cannot click");
    Check(!menuButton.Pressed(true) && !menuButton.Held,"no delayed click");
    Check(!menuButton.Pressed(false) && menuButton.Pressed(true) && menuButton.Held,"fresh menu click");
    Check(!menuButton.Pressed(true) && menuButton.Held,"menu drag stays held without repeated clicks");
    menuButton.Reset();
    Check(!menuButton.Pressed(true) && !menuButton.Held,"leaving menu drops held trigger");
    menuButton.Pressed(false);
    Check(!menuButton.Pressed(true,false) && !menuButton.Pressed(true,true) && !menuButton.Held,"grip must precede menu trigger");
    menuButton.Pressed(false);
    Check(menuButton.Pressed(true,true) && menuButton.Held,"grip then trigger accepted");
    var builder=new BuildInput();
    BuildInput.State Edit(BuildInput.Mode mode=BuildInput.Mode.Blocks,bool up=false,bool down=false,
        bool left=false,bool right=false,bool lb=false,bool rb=false,bool a=false,bool x=false,bool y=false,
        float sx=0,float sy=0,long now=0)=>builder.Sample(mode,up,down,left,right,lb,rb,a,x,y,sx,sy,now);
    const BuildInput.Mode normal=BuildInput.Mode.Normal,paint=BuildInput.Mode.Paint;
    Check(Edit(normal)==default,"ordinary movement unaffected");
    Check(Edit().Reserved==BuildInput.Group.BlockKeys,"grip reserves block controls");
    Check(Edit(up:true).Pitch==-1 && Edit(down:true).Pitch==1,"pitch pair");
    Check(Edit(left:true).Yaw==-1 && Edit(right:true).Yaw==1,"yaw pair");
    Check(Edit(left:true,up:true).Pitch==0 && Edit(left:true,up:true).Yaw==0,"diagonal cannot turn two axes");
    Check(Edit(lb:true).Roll==1 && Edit(rb:true).Roll==-1 && Edit(lb:true,rb:true).Roll==0,"roll pair");
    Check(Edit(x:true).Symmetry && !Edit(x:true).Symmetry,"symmetry edge");
    Check(Edit(y:true).Setup && !Edit(y:true).Setup,"setup edge");
    Check(Edit(a:true).Palette && Edit(a:true).Palette,"hold palette action");
    Check(Edit(normal,a:true).Owns(BuildInput.Group.A),"no jump after palette");
    Check(Edit(normal)==default,"button release rearms");
    Check(!Edit(normal,up:true).Owns(BuildInput.Group.Pad) && Edit(up:true).Pitch==0,"grip after dpad cannot rotate");
    Edit();
    Check(Edit(up:true).Pitch==-1 && Edit(normal,up:true).Owns(BuildInput.Group.Pad),"rotation cannot change toolbar on release");
    Edit();
    Check(Edit(sx:.7f,sy:.7f).Variant==0 && Edit(sx:.7f,sy:.7f).Distance==0,"ambiguous stick diagonal");
    foreach(int sign in new[]{-1,1}) {
        Edit();
        Check(Edit(sx:.6f*sign).Variant==0 && Edit(sx:.9f*sign).Variant==sign,"flick one variant");
        Check(Edit(sx:sign,now:1000).Variant==0 && Edit(sy:sign,now:1000).Distance==0,"horizontal latch until centered");
        Edit();
        Check(Edit(sy:sign).Distance==sign && Edit(sy:sign,now:379).Distance==0,"distance initial and delay");
        Check(Edit(sy:sign,now:380).Distance==sign && Edit(sy:sign,now:504).Distance==0 && Edit(sy:sign,now:505).Distance==sign,"distance repeat");
        Check(Edit(sy:-sign,now:800).Distance==0,"reversal needs center");
        Check(Edit(normal,sy:sign).Owns(BuildInput.Group.Look),"held distance never turns camera on release");
        Check(!Edit(normal).Owns(BuildInput.Group.Look),"centering restores look");
    }
    foreach(var (sx,sy) in new[]{(.22f,0f),(.2f,.2f),(0f,-.19f)}) {
        Edit();
        Edit(sx:sx,sy:sy);
        Check(Edit(normal,sx:sx,sy:sy).Owns(BuildInput.Group.Look),"filtered stick still displaced on grip release");
        Check(!Edit(normal).Owns(BuildInput.Group.Look),"zero filtered stick releases camera");
    }
    Edit(paint);
    Check(Edit(paint,left:true).Color==-1 && Edit(paint,left:true).Color==0,"previous paint once");
    Edit(paint);
    Check(Edit(paint,right:true).Color==1,"next paint");
    var paintFrame=Edit(paint,a:true,x:true,y:true,sy:1,lb:true);
    Check(paintFrame.Palette && !paintFrame.Setup && !paintFrame.Symmetry && paintFrame.Distance==0 && paintFrame.Roll==0,"paint tool only");
    Check(!paintFrame.Owns(BuildInput.Group.Look) && !paintFrame.Owns(BuildInput.Group.Roll),"aim with paint tool");
    builder.Reset();
    var stale=Edit(up:true,a:true,x:true,y:true,sx:1,lb:true);
    Check(!stale.Symmetry && !stale.Palette && !stale.Setup && stale.Pitch==0 && stale.Roll==0 && stale.Variant==0,"menu return held inputs blocked");
    Edit();
    Check(Edit(y:true).Setup && Edit(normal,y:true).Owns(BuildInput.Group.Y),"setup cannot open terminal on release");
    Edit();
    Check(Edit(rb:true).Roll==-1 && Edit(normal,rb:true).Owns(BuildInput.Group.Roll),"block roll cannot roll player on release");
    Edit();
    Check(Edit(x:true).Symmetry && Edit(normal,x:true).Owns(BuildInput.Group.X),"symmetry cannot crouch on release");
    var pad=new ToolbarInput();
    ToolbarInput.Keys Tap(bool lt=false,bool u=false,bool d=false,bool l=false,bool r=false,bool fly=false)=>pad.Sample(lt,u,d,l,r,fly);
    Check(Tap(u:true).Page==1,"up goes to previous toolbar");
    Check(Tap(u:true)==default,"no repeat on hold");
    Tap(); Check(Tap(d:true).Page==-1,"down goes to next toolbar");
    Tap(); Check(Tap(l:true).Tile==1,"left selects previous tool");
    Tap(); Check(Tap(r:true).Tile==-1,"right selects next tool");
    Tap(); Check(Tap(l:true,d:true)==default,"ignore diagonals");
    pad.Reset(); Check(Tap(u:true)==default,"settings release gate");
    Tap(); Check(Tap(u:true).Page==1,"rearmed");
    Tap();
    var tool=new ToolInput();
    Check(tool.Sample(true,false,false)==ToolInput.Action.None,"tool ready");
    bool quiet=true;
    for (int tick=0;tick<6000;tick++) quiet &= Tap(lt:true)==default && tool.Sample(true,false,true)==ToolInput.Action.None;
    Check(quiet,"holding the layer alone is always idle");
    foreach(bool fly in new[]{false,true}) {
        Tap(lt:true);
        Check(Tap(lt:true,l:true,fly:fly)==new ToolbarInput.Keys(0,0,ToolbarInput.Shortcut.Lights),"left lights");
        Check(Tap(lt:true,l:true,fly:fly)==default && Tap(l:true,fly:fly)==default,"no falling through to tools");
        Tap(lt:true);
        Check(Tap(lt:true,r:true,fly:fly)==new ToolbarInput.Keys(0,0,ToolbarInput.Shortcut.Dampeners),"right dampeners");
        Tap(lt:true);
        Check(Tap(lt:true,u:true,fly:fly)==(fly?new ToolbarInput.Keys(0,0,ToolbarInput.Shortcut.NightVision):default),"up night vision in flight only");
        Tap(lt:true);
        Check(Tap(lt:true,d:true,fly:fly)==(fly?new ToolbarInput.Keys(0,0,ToolbarInput.Shortcut.Park):default),"down park in flight only");
        Check(Tap(lt:true,d:true,fly:fly)==default && Tap(d:true,fly:fly)==default,"no repeated parking or toolbar change");
        Tap();
        Check(Tap(d:true,fly:fly).Page==-1 && Tap(lt:true,d:true,fly:fly)==default,"late LT cannot park");
        Tap();
        Check(Tap(lt:true,d:true,r:true,fly:fly)==default,"ignore diagonal parking");
    }
    var ship=new CubeGridComponent();
    var foot1=new MagneticBlockComponent {AutoLock=true};
    var foot2=new MagneticBlockComponent();
    var excluded=new MagneticBlockComponent {IsParkingControlEnabled=false};
    ship.ParkingBrakes.AddRange(new Brake[]{foot1,foot2,excluded,new Brake()});
    ParkingShortcut.Bind(ship);
    ParkingShortcut.Arm();
    Check(ParkingShortcut.Prefix(ship) && !foot2.AutoLock,"undispatched shortcut cannot be consumed");
    ParkingShortcut.Cancel();
    bool Park() { ParkingShortcut.Arm(); ParkingShortcut.Confirm(); return ParkingShortcut.Prefix(ship); }
    Check(ParkingShortcut.Prefix(ship) && !foot2.AutoLock,"ordinary park command unaffected");
    ship.ParkingState=GridParkingState.IsParked; foot1.IsParked=true; foot2.CanPark=true;
    Check(Park() && ParkingShortcut.Notice=="UNPARK" && !foot2.AutoLock,"locked foot wins over ready");
    foot1.IsParked=false; ship.ParkingState=GridParkingState.CanPark;
    Check(Park() && ParkingShortcut.Notice=="PARK" && !foot2.AutoLock,"in range delegates to native parking");
    ship.ParkingState=GridParkingState.Idle;
    Check(Park() && !foot2.AutoLock,"detector wins over stale idle state");
    foot2.CanPark=false;
    Check(!Park() && foot1.AutoLock && foot2.AutoLock && !excluded.AutoLock,"idle mixed gear enables participating feet");
    Check(ParkingShortcut.Notice=="AUTO LOCK ON" && ParkingShortcut.Prefix(ship) && foot1.AutoLock,"one shortcut consumed");
    Check(!Park() && !foot1.AutoLock && !foot2.AutoLock && ParkingShortcut.Notice=="AUTO LOCK OFF","all on toggles off");
    ParkingShortcut.Arm(); ParkingShortcut.Confirm();
    var otherShip=new CubeGridComponent();
    Check(ParkingShortcut.Prefix(otherShip) && !foot1.AutoLock,"otherShip ship untouched");
    ParkingShortcut.Bind(otherShip);
    Check(ParkingShortcut.Prefix(ship) && !foot1.AutoLock,"seat change cancels request");
    ParkingShortcut.Arm(); ParkingShortcut.Cancel(); ParkingShortcut.Confirm();
    Check(ParkingShortcut.Prefix(otherShip) && ParkingShortcut.Notice==null,"unbound input cancels request");
    ParkingShortcut.Arm(); ParkingShortcut.Confirm();
    Check(ParkingShortcut.Prefix(otherShip) && ParkingShortcut.Notice=="NO AUTO LOCK GEAR","no gear");
    ParkingShortcut.Bind(null);
    Check(tool.Sample(true,false,false)==ToolInput.Action.None,"release modifier alone");
    Check(tool.Sample(true,true,true)==ToolInput.Action.Secondary,"modifier and right trigger");
    Check(tool.Sample(true,true,false)==ToolInput.Action.Secondary,"releasing layer first never places");
    Check(tool.Sample(true,false,false)==ToolInput.Action.None,"release right");
    Check(tool.Sample(true,true,false)==ToolInput.Action.Primary,"standard tool");
    Check(tool.Sample(true,true,true)==ToolInput.Action.Primary,"late modifier cannot remove");
    Check(tool.Sample(true,false,true)==ToolInput.Action.None,"right release with layer held");
    Check(tool.Sample(true,true,true)==ToolInput.Action.Secondary,"repeated modified click");
    tool.Reset();
    Check(tool.Sample(true,true,false)==ToolInput.Action.None,"no held input across menus");
    tool.Sample(true,false,false);
    Check(tool.Sample(false,true,true)==ToolInput.Action.None,"no tool while pointing");
    var fingerLayer=new LeftTrigger();
    Check(!fingerLayer.IsLayer(true,true),"left pointer owns trigger");
    Check(!fingerLayer.IsLayer(true,false),"releasing grip cannot start layer during click");
    fingerLayer.IsLayer(false,false);
    Check(fingerLayer.IsLayer(true,false),"free left hand selects layer");
    Check(fingerLayer.IsLayer(true,true),"gripping after trigger never clicks");
    foreach(char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789") Check(SmoothFont.Get(c).Length>0 && SmoothFont.Get(c)!=SmoothFont.Get('?'),"stroke "+c);
    Check(SuitInfo.Percent(.747f)==75 && SuitInfo.Percent(2)==100 && SuitInfo.Percent(-1)==0 && SuitInfo.Percent(float.NaN)==-1,"suit values");
    var gauges=new uint[1280*104];
    var suit=new SuitInfo(0,10,50,100);
    SuitPanel.Draw(gauges,suit);
    var stacked=new uint[gauges.Length];
    SuitPanel.StackGauges(gauges,stacked);
    for(int y=0;y<104;y++) {
        Check(gauges.AsSpan(y*1280,640).SequenceEqual(stacked.AsSpan(y*640,640)),"upper gauges");
        Check(gauges.AsSpan(y*1280+640,640).SequenceEqual(stacked.AsSpan((y+104)*640,640)),"lower gauges");
    }
    Check(gauges[74*1280+20]==0xff594734 && gauges[74*1280+340]==0xff5195ff,"empty and low bars");
    Check(gauges[74*1280+798]==0xfff9dd59 && gauges[74*1280+799]==0xff594734 && gauges[74*1280+1257]==0xfff9dd59,"half and full bars");
    Check(new TileInfo(new[]{"WELDER"},0,2).Caption()=="2/1/WELDER","toolbar page, slot and tool");
    Check(new TileInfo(new string[9],-1,2).Caption()=="2/0","empty hands");
    Check(new TileInfo(new string[9],-1,0).Caption()=="","unknown toolbar");
    var preview=new TileInfo(new[]{"WELDER","DRILL",""},1,2);
    Check(preview.Caption(11)=="2/1/WELDER" && preview.Caption()=="2/2/DRILL","hover preserves selection");
    Check(preview.Caption(13).EndsWith("EMPTY SLOT") && preview.Caption(28)=="2/0","empty captions");
    var beam=MenuReticle.BeamPixels(false);
    Check(beam.Length==5120 && beam[2048]==beam[3071] && beam[2048]!=beam[0],"beam spans both endpoints");
    Check(beam[2048]!=MenuReticle.BeamPixels(true)[2048],"beam press feedback");
    var pointer=MenuReticle.Draw(false);
    Check(pointer[0]==0 && pointer[32*64+32]==0xfffff283 && MenuReticle.Draw(true)[32*64+32]==0xff52bcff,"menu hover and press");
    var idleView=new VrView();
    Check(idleView.Toggle()==idleView && !idleView.Stereo,"no override in menus");
    foreach(bool footVR in new[]{false,true})
    foreach(bool seatVR in new[]{false,true})
    {
        var seatIdentity=new object();
        var onFoot=idleView.Update(null,true,footVR,seatVR);
        Check(onFoot.OnFoot && !onFoot.Seated && onFoot.Stereo==footVR,"walking default");
        var swapped=onFoot.Toggle();
        Check(swapped.Stereo!=footVR && swapped.Toggle()==onFoot,"toggle back on foot");
        Check(ReferenceEquals(swapped,swapped.Update(null,true,footVR,!seatVR)),"keep override on unrelated edit");
        var inSeat=swapped.Update(seatIdentity,false,footVR,seatVR);
        Check(inSeat.Seated && !inSeat.OnFoot && inSeat.Stereo==seatVR && !inSeat.Temporary,"seat entry uses saved mode");
        var changed=inSeat.Toggle();
        Check(changed.Stereo!=seatVR && changed.Toggle()==inSeat,"toggle back in seat");
        Check(ReferenceEquals(changed,changed.Update(seatIdentity,false,footVR,seatVR)),"same seat preserves override");
        Check(changed.Update(null,true,footVR,seatVR)==onFoot,"exit restores foot mode");
        Check(changed.Update(new object(),false,footVR,seatVR).Stereo==seatVR,"other seat uses saved mode");
        Check(!changed.Update(seatIdentity,false,footVR,!seatVR).Temporary,"live preference takes priority");
        Check(changed.Update(null,false,footVR,seatVR)==idleView,"unload clears override");
    }
    var target=new LayerClick();
    target.Sample(false,false);
    Check(target.Sample(true,true) && !target.PlainHeld,"LT shortcut has no plain action");
    Check(!target.Sample(true,true) && !target.Sample(false,true) && !target.PlainHeld,"one click and no fallback on LT release");
    target.Sample(false,false);
    Check(!target.Sample(false,true) && target.PlainHeld,"ordinary action on next click");
    var click=new LayerClick();
    Check(!click.Sample(true,true),"held B cannot exit on seat entry");
    Check(!click.Sample(false,false),"released B arms exit");
    Check(!click.Sample(false,true),"plain B cannot exit");
    Check(!click.Sample(true,true),"pressing LT late cannot eject");
    Check(!click.Sample(true,false) && click.Sample(true,true),"fresh LT+B exit");
    Check(!click.Sample(true,true),"held LT+B cannot repeat");
    click.Reset();
    Check(!click.Sample(true,true),"held settings cancel cannot eject");
    Check(!click.Sample(false,false) && !click.Sample(false,true),"stick click alone for sprint");
    for(int i=0;i<120;i++) Check(!click.Sample(false,true),"holding sprint never opens settings");
    Check(!click.Sample(true,false) && click.Sample(true,true),"immediate LT stick click");
    Check(!click.Sample(true,true),"holding LT stick click cannot close settings");
    Check(!click.Sample(true,false) && click.Sample(true,true),"new click can close settings");
    var editor=new LayerClick();
    Check(!editor.Sample(false,false) && !editor.PlainHeld,"Y ready");
    Check(editor.Sample(true,true) && !editor.PlainHeld,"LT+Y editor only");
    Check(!editor.Sample(false,true) && !editor.PlainHeld,"releasing LT first cannot open terminal");
    editor.Sample(false,false);
    Check(!editor.Sample(false,true) && editor.PlainHeld,"plain Y terminal");
    Check(!editor.Sample(true,true) && editor.PlainHeld,"late LT cannot open editor");
    editor.Reset();
    Check(!editor.Sample(false,true) && !editor.PlainHeld,"held Y cannot reopen a menu after reset");
    var boost=new LayerClick();
    boost.Sample(false,false);
    Check(!boost.Sample(false,true) && boost.PlainHeld,"left stick boost");
    Check(!boost.Sample(false,true) && boost.PlainHeld,"held stick continues boost");
    Check(!boost.Sample(false,false) && !boost.PlainHeld,"release stops boost input");
    Check(boost.Sample(true,true) && !boost.PlainHeld,"LT stick settings only");
    Check(!boost.Sample(false,true) && !boost.PlainHeld,"releasing LT first does not boost");
    var lift=new FaceButtons();
    var held=lift.Sample(true,false,true,false);
    Check(!held.PlainA && !held.HoldX,"menu buttons cannot thrust");
    lift.Sample(false,false,false,false);
    Check(lift.Sample(true,false,false,false).PlainA,"rise after release");
    var faceButtons=new FaceButtons();
    FaceButtons.State PressFace(bool a=false,bool b=false,bool x=false,bool layer=false)=>faceButtons.Sample(a,b,x,layer);
    PressFace();
    Check(PressFace(a:true)==new FaceButtons.State(true,false,false,false),"A jump / ascend");
    Check(PressFace(a:true,layer:true).PlainA,"late LT does not toggle jetpack");
    PressFace();
    Check(PressFace(a:true,layer:true)==new FaceButtons.State(false,true,false,false),"LT A jetpack only");
    Check(PressFace(a:true,layer:true)==default,"holding A cannot retoggle");
    Check(PressFace(a:true)==default,"releasing LT does not ascend");
    PressFace(layer:true);
    Check(PressFace(a:true,layer:true).LayerA,"new A toggles again");
    PressFace();
    Check(PressFace(x:true).HoldX && PressFace(x:true).HoldX,"hold X to descend");
    Check(PressFace(b:true)==new FaceButtons.State(false,false,true,false),"B interact without jetpack");
    faceButtons.Reset();
    Check(!PressFace(b:true).HoldB,"B held across context stays inactive");
    PressFace();
    Check(PressFace(b:true).HoldB,"B rearmed after release");
    faceButtons.Reset();
    Check(!PressFace(x:true).HoldX,"no descent on exit");
    Check(FlightAxes.Roll(.23f,true,false)==-1f,"LB rolls left");
    var brake=new ThrottleBrake();
    var deflected=new Vector3(.7f,-1,.4f);
    Check(brake.Apply(deflected,false,true,1)==deflected && !brake.Active,"free LT remains a modifier");
    Check(brake.Apply(deflected,true,true,2)==deflected && !brake.Active,"trigger held through grab is not a fresh brake");
    Check(brake.Apply(deflected,true,false,3)==deflected,"throttle ready");
    Check(brake.Apply(deflected,true,true,4)==Vector3.Zero && brake.Active,"neutralize all axes for dampeners");
    var counter=new Vector3(-1,.4f,.12f);
    brake.Sample(counter,5);
    Check(brake.Apply(deflected,true,true,6)==counter,"dampeners off use counterthrust on all axes");
    Check(brake.Apply(deflected,true,true,156)==Vector3.Zero,"stale braking input cleared");
    Check(brake.Apply(deflected,true,false,157)==deflected && !brake.Active,"release restores throttle");
    Check(brake.Apply(deflected,true,true,158)==Vector3.Zero,"a new squeeze starts neutral");
    brake.Sample(counter,159);
    Check(brake.Apply(deflected,false,true,160)==deflected && !brake.Active,"loss of grip stops braking");
    brake.Reset();
    Check(brake.Apply(deflected,true,true,161)==deflected && !brake.Active,"no brake carried through menu");
    Check(ThrottleBrake.Axis(0,0,12,18)==0 && ThrottleBrake.Axis(.004f,0,12,18)==0,"stationary deadband");
    Check(ThrottleBrake.Axis(20,0,12,18)==-1 && ThrottleBrake.Axis(-20,0,12,18)==1,"both directions saturate");
    Check(ThrottleBrake.Axis(-1,0,0,20)==0 && ThrottleBrake.Axis(float.NaN,0,1,1)==0,"unavailable thrust or velocity");
    Check(Math.Abs(ThrottleBrake.Axis(0,-10,20,12)-.5f)<.0001f,"gravity compensation");
    Check(Math.Abs(ThrottleBrake.Axis(-1.2f,0,20,12,16,10,2)-.125f)<.0001f,"positive braking thrust");
    Check(Math.Abs(ThrottleBrake.Axis(1.2f,0,20,12,16,10,2)+.2f)<.0001f,"negative braking thrust");
    Check(Math.Abs(ThrottleBrake.Axis(-1.2f,-10,20,12,16,10,2)-.875f)<.0001f,"gravity reduces super dampener gain");
    Check(Math.Abs(ThrottleBrake.Axis(.3f,-10,20,12,16,10,2)-.45f)<.0001f,"upward thrust while rising uses regular rating");
    foreach(float initial in new[]{-30f,-2f,2f,30f}) {
        float speed=initial;
        for(int frame=0;frame<300;frame++) {
            float thrust=ThrottleBrake.Axis(speed,0,12,18);
            if(thrust*speed>0) throw new Exception("brake reverses through zero");
            speed+=thrust*(thrust>0?12:18)/60;
        }
        Check(Math.Abs(speed)<.01f,"brake settles with uneven thrusters");
    }
    Check(FlightAxes.Roll(-.23f,false,true)==1f,"RB rolls right");
    Check(FlightAxes.Roll(.23f,false,false)==.23f,"release restores wrist");
    Check(FlightAxes.Roll(-.23f,true,true)==-.23f,"calibration chord keeps wrist");
    // The right grip has no influence on lift. Only the left throttle owns it.
    foreach(bool a in new[]{false,true})
    foreach(bool x in new[]{false,true}) {
        float buttons=(a?1f:0f)-(x?1f:0f);
        foreach(float y in new[]{-1f,-.6f,0,.6f,1f}) {
            Check(FlightAxes.Lift(y,false,a,x)==buttons,"A and X control lift whenever throttle free");
            Check(FlightAxes.Lift(y,true,a,x)==y,"throttle controls lift even at neutral");
        }
    }
    foreach(bool progressive in new[]{false,true}) {
        Check(FlightAxes.Scale(-1,progressive)==0 && FlightAxes.Scale(.14f,progressive)==0,"throttle dead zone");
        Check(FlightAxes.Scale(1,progressive)==1 && FlightAxes.Scale(1.5f,progressive)==1,"full throttle");
        float last=0;
        for (int tick=1;tick<=100;tick++) {
            float x=tick/100f;
            float scaled=FlightAxes.Scale(.14f+.86f*x,progressive);
            Check(scaled>last && scaled<=1 && (progressive?scaled<=x+.00001f:Math.Abs(scaled-x)<.00001f),"throttle range");
            last=scaled;
        }
    }
    Check(Math.Abs(FlightAxes.Scale(.57f,true)-.375f)<.00001f,"progressive midpoint");
    Check(Math.Abs(FlightAxes.Scale(.57f,false)-.5f)<.00001f,"linear midpoint");
    Check(FlightAxes.Scale(.785f,true)-FlightAxes.Scale(.57f,true) >
        FlightAxes.Scale(.57f,true)-FlightAxes.Scale(.355f,true),"throttle gain increases");
    Check(FlightCue.Monitor(Vector3.Zero,2)==null,"stopped MFD");
    Check(FlightCue.Monitor(new(float.NaN,0,-1),2)==null,"invalid camera velocity");
    Check(FlightCue.Monitor(new(0,0,-10),2) is {Arrow:false,Position.X:0,Position.Y:0},"straight camera vector");
    Check(FlightCue.Monitor(new(0,0,10),2) is {Arrow:true,Position.Y:<0},"reverse camera arrow");
    Check(FlightCue.Monitor(new(10,0,0),2) is {Arrow:true,Position.X:>.9f and <.92f},"side camera arrow");
    Check(FlightCue.Monitor(new(0,1,-10),2) is {Arrow:false,Position.Y:>.082f and <.083f},"monitor projection");
    var still=FlightCue.From(Vector3.Zero,Vector3.Zero,100);
    Check(!still.Moving && !still.HasGravity && still.Altitude==null,"no readouts at rest in space");
    var straight=FlightCue.From(new(0,0,-12),new(0,-9.80665f,0),0);
    Check(straight.Moving && straight.Marker==Vector2.Zero && !straight.AtEdge && straight.Speed==12,"forward marker");
    Check(straight.Pitch==0 && straight.Up==Vector2.UnitY && straight.G==1 && straight.Altitude==0,"level at sea level");
    var pitched=FlightCue.From(new(.5f,-.25f,-10),new(0,-.8660254f,.5f),null);
    Check(Math.Abs(pitched.Pitch-30)<.001f && Math.Abs(pitched.Rung(30))<.0001f && pitched.Rung(25)<0,"pitch marks");
    Check(pitched.HasGravity && pitched.Altitude==null && pitched.Marker==new Vector2(.05f,-.025f),"drift and unknown altitude");
    var bank=FlightCue.From(new(5,0,0),new(-1,0,0),52);
    Check(bank.Up==Vector2.UnitX && bank.Pitch==0,"bank");
    Check(bank.AtEdge && !bank.Aft && Math.Abs(bank.Marker.X-.127f)<.0001f,"lateral drift");
    var rear=FlightCue.From(new(0,0,4),Vector3.Zero,null);
    Check(rear.AtEdge && rear.Aft && rear.Marker.Y<0,"straight aft");
    var vertical=FlightCue.From(new(0,5,0),Vector3.UnitZ,null);
    Check(vertical.Pitch==90 && float.IsFinite(vertical.Up.Length()) && vertical.Marker.Y>0,"vertical");
    var invalid=FlightCue.From(new(float.NaN,1,1),new(1,1,float.NaN),42);
    Check(!invalid.Moving && invalid.Speed==0 && !invalid.HasGravity,"invalid telemetry");
    Check(!FlightCue.From(new(0,0,-.01f),Vector3.Zero,null).Moving,"jitter");
    var marker=new Vector3(.125f,.24f,-.216f);
    var passengerId=new Guid("ed490151-d0bd-482e-b5d8-d942fe467f4f");
    var flightId=new Guid("5f07b239-cc5f-40d3-a135-3b65db267e2a");
    Check(Cabin.Identify(new("c2dbc3fb-198f-4b71-b3c7-bb69f9d258ec"),passengerId,marker,null)=="FlightSeat","flight model");
    Check(Cabin.Identify(new("96b0ffdc-3e90-4398-9bc0-443ddb7d94cb"),flightId,marker,null)=="Passenger","passenger model");
    Check(Cabin.Identify(Guid.Empty,passengerId,marker,new Vector3(.125f,.585f,.099f))=="FlightSeat","flight head");
    Check(Cabin.Identify(Guid.Empty,flightId,marker,new Vector3(.075f,.585f,.15f))=="Passenger","passenger head");
    Check(Cabin.Identify(Guid.Empty,Guid.Empty,marker,null)=="Passenger","unknown chair");
    Check(Cabin.Identify(new("93524a87-56ad-4604-84e7-c568cea5552e"),Guid.Empty,null,null)=="ControlSeat","control model");
    Check(Cabin.Identify(new("334678e7-ce0b-8b5e-8935-b4e731cec4e2"),Guid.Empty,null,null)=="FighterCockpit","HaxVR SDK cockpit");
    Check(Cabin.Identify(new("ff31ff0e-dd46-418b-8120-a6f0cfc4e47c"),Guid.Empty,null,null)=="FighterCockpit","fighter model");
    Check(Cabin.Identify(new("d995e172-50b9-464f-82f9-3f09bbc1fe87"),Guid.Empty,null,null)=="Cockpit","compact model");
    var cameraEntry=new SeatCameraEntry(0);
    Check(cameraEntry.Request(0,false,false,false),"choose first before possession");
    Check(!cameraEntry.Request(25,false,false,false),"do not spam unobserved seat");
    Check(!cameraEntry.Request(50,true,true,false),"verify active controller after possession");
    Check(cameraEntry.Request(110,true,false,true),"saved view restored external");
    foreach(long t in new long[]{130,150,170})
        Check(!cameraEntry.Request(t,true,true,false),"first person confirmed");
    Check(cameraEntry.CanAlign && !cameraEntry.Done,"align while waiting for a late restore");
    Check(cameraEntry.Request(225,true,false,true),"late restore after several fast frames");
    foreach(long t in new long[]{250,275,310})
        Check(!cameraEntry.Request(t,true,true,false),"confirm restored first person");
    Check(cameraEntry.Done && !cameraEntry.Request(330,true,false,true),"leave later view changes alone");
    cameraEntry=new SeatCameraEntry(300);
    Check(!cameraEntry.Request(300,true,false,false),"leave named camera alone");
    Check(cameraEntry.Request(340,true,false,true),"next seat starts fresh");
    SeatCameraEntry.ManualView();
    Check(!cameraEntry.Request(450,true,false,true) && cameraEntry.Done,"respect immediate manual view");
    cameraEntry=new SeatCameraEntry(500);
    Check(!cameraEntry.Request(3100,true,false,true) && cameraEntry.Done,"entry timeout");
    var rec=new CenterRequest();
    Check(!rec.Consume(false,false) && rec.Consume(true,false),"initial tracked center");
    Check(!rec.Consume(true,false) && !rec.Consume(true,false),"seat transitions keep heading");
    Check(!rec.Consume(false,true) && rec.Consume(true,false),"dashboard defers explicit center");
    Check(!rec.Consume(false,false) && !rec.Consume(true,false),"tracking recovery keeps heading");
    Check(rec.Consume(true,true) && !rec.Consume(true,false),"manual center once");
    CockpitLayout.HudEnabled=false;
    CockpitLayout.ThirdPerson=false;
    Check(CockpitLayout.HideFreeHud(true,false) && !CockpitLayout.HideFreeHud(false,false),"hide walking toolbar, keep console");
    CockpitLayout.ThirdPerson=true;
    Check(CockpitLayout.HideFreeHud(false,false) && !CockpitLayout.HideFreeHud(false,true),"hide external toolbar, keep menus");
    CockpitLayout.ToggleHud();
    Check(!CockpitLayout.HideFreeHud(true,false) && !CockpitLayout.HideFreeHud(false,false),"restore both free toolbars");
    CockpitLayout.ThirdPerson=false;
    var tap=new FingerPress();
    Check(tap.Sample(true,false,true,true,100)==0 && !tap.Pressing,"unhighlighted trigger must use normal curl");
    Check(tap.Sample(true,true,false,true,115)==0 && !tap.Pressing,"already squeezed before hover");
    Check(tap.Sample(false,true,true,true,130)==0 && !tap.Pressing,"control grip suppresses tap");
    Check(tap.Sample(true,true,true,true,200)>0 && tap.Pressing,"highlighted trigger initiates tap");
    Check(MathF.Abs(tap.Sample(true,false,false,true,245)-.16f)<.0001f,"small tap peak");
    Check(tap.Sample(true,false,false,true,320)<.08f,"tap returns");
    Check(tap.Sample(true,false,false,true,410)==0 && tap.Pressing,"held click does not curl");
    Check(tap.Sample(true,false,false,false,425)==0 && !tap.Pressing,"trigger release");
    tap.Sample(true,true,true,true,500); tap.Reset();
    Check(!tap.Pressing,"tracking loss");
    foreach (string name in new[]{"Cockpit","FighterCockpit","FlightSeat","ControlSeat"}) {
        CockpitLayout.Seat=name;
        CockpitLayout.CameraOverride=false; CockpitLayout.HudEnabled=true;
        var c=Cabin.For(name);
        Check(c.Name==name,name);
        Check(CockpitLayout.CanShowSwitch(4)==(name=="FighterCockpit"),"fighter only night vision");
        if(name=="Cockpit") Check(c.Point(6).Y==-.378f && c.Point(7).Y==-.378f,"both grips below tips");
        var command=new CockpitInputHandlerDefinition();
        var hand=new PilotHand();
        var other=new PilotHand{Valid=false};
        var tests=new CockpitLayout();
        tests.Use(c);
        PilotModel.Inspect(c,Check);
        float expectedLift=(name=="FlightSeat" || name=="Cockpit")?.10f:0f;
        Check(Math.Abs(CockpitLayout.Offset.Y-(-.10f+expectedLift))<.0001f,"seat height "+name);
        Check(Math.Abs(Vector3.Dot(c.DisplayNormal,c.DisplayUp))<.0001f,"display up "+name);
        Check(Math.Abs(Vector3.Dot(c.DisplayNormal,c.DisplayRight))<.0001f,"display right "+name);
        Check(Math.Abs(Vector3.Distance(c.DisplayCenter,c.Glass)-.003f)<.0001f,"display depth "+name);
        Check(Vector3.Distance(c.Point(9),c.Point(11)-c.StripPitch*c.StripRight)<.00001f,"previous beside slot one");
        Check(Vector3.Distance(c.Point(28),c.Point(19)+c.StripPitch*c.StripRight)<.00001f,"empty hands after slot nine");
        Check(Vector3.Distance(c.Point(10),c.Point(28)+c.StripPitch*c.StripRight)<.00001f,"next after empty hands");
        Check(c.PanelNormal(9)==c.PanelNormal(15) && c.PanelNormal(10)==c.PanelNormal(15),"arrows match rail tilt");
        Check(Math.Abs(Vector3.Distance(c.Point(11),c.Point(19))-8*c.StripPitch)<.0001f,"tool pitch "+name);
        var mid=(c.Point(9)+c.Point(10))*.5f;
        if (name=="FlightSeat") {
            float rightEdge=mid.X+LowerHud.Half*c.StripPitch;
            float screenLeft=c.DisplayCenter.X-c.DisplayWidth/2;
            Check(Math.Abs(mid.X)<.001f && mid.Y<-.25f,"flight toolbar low and centered");
            Check(rightEdge+.08f<screenLeft,"flight toolbar clear of display");
            Check(c.StripRight==Vector3.UnitX && c.PanelNormal(15).Z>.7f,"flight strip faces pilot");
        }
        foreach(int key in new[]{9,11,12,13,14,15,16,17,18,19,28,10}) {
            float x=Vector3.Dot(c.Point(key)-mid,c.StripRight)/c.StripPitch;
            Check(LowerHud.Hit(x,0)==key,"physical and external hit agree "+name+" "+key);
        }
        foreach(int key in new[]{1,2,3,4,5,20,21,22,23,24,25,26,27}) {
            var d=c.Point(key)-mid;
            float dx=Math.Max(0,Math.Abs(Vector3.Dot(d,c.StripRight))-LowerHud.Half*c.StripPitch);
            float y=Vector3.Dot(d,Vector3.Cross(c.PanelNormal(15),c.StripRight));
            float dy=y-Math.Clamp(y,-c.StripPitch/2,(LowerHud.RowY+LowerHud.RowHeight/2)*c.StripPitch);
            Check(dx*dx+dy*dy>.011f*.011f,"switch clearance "+name+" "+key);
        }
        Check(c.Point(6).X<-.35f && c.Point(7).X>.35f,"grip separation "+name);
        Check(Vector3.Distance(CockpitLayout.Location(6)+CockpitLayout.Offset,c.Point(6))<.0001f,"anchored grip "+name);
        var rail=name switch {
          "FighterCockpit"=>new Vector3(0,-.647f,-.598f), "Cockpit"=>new Vector3(0,-.519f,-.473f),
          "FlightSeat"=>new Vector3(0,-.295f,-.525f), _=>new Vector3(0,-.589f,-.508f)
        };
        Check(MathF.Abs(Vector3.Dot(c.Point(15)-rail,c.PanelNormal(15))-.012f)<.0001f,"strip separation "+name);
        ToolbarMirror.Visible=true;
        var levelUp=Vector3.Cross(c.PanelNormal(15),c.StripRight);
        for(int group=1;group<=2;group++) {
            hand.Tip=mid-CockpitLayout.Offset+c.StripPitch*(c.StripRight*(group==1?-5.2f:-3.7f)+levelUp*LowerHud.RowY);
            hand.TriggerDown=hand.TriggerEdge=false;
            hand.Down=true;
            tests.Reset();
            Check(tests.Step(hand,other,command,0)==null && CockpitLayout.LevelHover==group && tests.Hot==-1,"non-clickable level "+group);
            hand.TriggerDown=hand.TriggerEdge=true;
            Check(tests.Step(hand,other,command,0)==null,"level cannot select nearby slot");
        }
        ToolbarMirror.Visible=false;
        var measured=name switch {
          "FighterCockpit"=>(.410f,.2194f), "Cockpit"=>(.410f,.2194f),
          "FlightSeat"=>(.144f,.0627f), _=>(.589f,.3255f)
        };
        foreach(float aspect in new[]{1f,3440f/1440,16f/9}) {
            float texel=c.DisplayAspect/aspect;
            Check(Math.Abs(c.DisplayWidth-measured.Item1)<.0002f &&
                Math.Abs(c.DisplayWidth/(aspect*texel)-measured.Item2)<.0002f,"camera fill "+name);
        }
        var ids=new HashSet<string>();
        TileInfo.Current=new(new string[9],1,1);
        for(int i=0;i<=28;i++) {
            if(i==6 || i==7 || (i==4 && name!="FighterCockpit"))continue;
            var position=CockpitLayout.Location(i);
            hand.Tip=hand.AimTip=hand.Previous=hand.PreviousAim=position;
            if (i!=27 && i!=28) tests.Reset();
            tests.Advance();
            int clicks=ButtonSound.Clicks;
            hand.TriggerDown=hand.TriggerEdge=true; hand.Down=false;
            tests.Step(hand,other,command,0);
            tests.Advance(); tests.Step(hand,other,command,0);
            Check(ButtonSound.Clicks==clicks,name+" relaxed hand "+i);
            hand.Down=true;
            hand.TriggerDown=true;
            tests.Step(hand,other,command,0);
            tests.Advance(); tests.Step(hand,other,command,0);
            Check(ButtonSound.Clicks==clicks,name+" closed hand "+i);
            hand.TriggerDown=hand.TriggerEdge=false;
            tests.Step(hand,other,command,0);
            Check(ButtonSound.Clicks==clicks,"early activation");
            tests.Advance();
            tests.Step(hand,other,command,0);
            Check(ButtonSound.Clicks==clicks,name+" hover activated "+i);
            Check(tests.Hot==i,name+" wrong target "+i);
            Check(tests.Highlighted(hand) && !tests.Highlighted(other),"highlight is hand-specific");
            Check(tap.Sample(true,tests.Highlighted(other),true,true,1000)==0 && !tap.Pressing,"other hand curl");
            Check(tap.Sample(true,tests.Highlighted(hand),true,true,1030)>0 && tap.Pressing,"press while highlighted");
            hand.TriggerDown=hand.TriggerEdge=true;
            var result=tests.Step(hand,other,command,0);
            float page=tests.PageDirection;
            hand.TriggerEdge=false;
            tests.Step(hand,other,command,0);
            Check(ButtonSound.Clicks==clicks+1,name+" click "+i);
            Check(tests.Hot==-1,"held trigger still armed");
            if(i<=5||i==8) Check(result?.Name==(i==8?"exit":new[]{"exit","light","damp","park","nv","power"}[i]),"switch "+i);
            if(i==9 || i==10) Check(result?.Name=="c8a4fec0-6a79-4a98-9653-f81048360668" && page==(i==9?1:-1),"toolbar paging");
            if(i>=11&&i<20)Check(result!=null&&ids.Add(result.Name),"slot "+i);
            if(i==24) Check(!CockpitLayout.HudEnabled && !CockpitLayout.CameraOverride,"HUD off");
            if(i==25) Check(!CockpitLayout.HudEnabled && CockpitLayout.CameraOverride,"external MFD stays independent");
            if(i==26) Check(CockpitLayout.Recenter==0,"premature center");
            if(i==28) Check(result?.Name=="ae3a28dd-2dcf-48c5-b4f1-83fdedc39ebc","touch empty hands");
            if(i==27) Check(result?.Name=="d5f6bd15-9693-413c-a05a-d3a641dd2afd","camera");
        }
        Check(CockpitLayout.Trim.Length()<.0001f,"opposite seat movements");
        tests.Advance(); hand.Down=true; tests.Step(hand,other,command,0);
        Check(CockpitLayout.Recenter!=0,"center");
        CockpitLayout.Recenter=0;
        tests.Reset(); tests.Advance();
        hand.Tip=hand.AimTip=hand.Previous=hand.PreviousAim=CockpitLayout.Location(24);
        hand.Down=true; hand.TriggerDown=hand.TriggerEdge=false;
        tests.Step(hand,other,command,0);
        Check(tests.Hot==24 && !CockpitLayout.HudEnabled,"hover without activation");
        hand.TriggerDown=hand.TriggerEdge=true;
        tests.Step(hand,other,command,0);
        Check(CockpitLayout.HudEnabled && CockpitLayout.CameraOverride,"restore HUD with camera on");
        tests.Reset(); tests.Advance(); hand.Held=true;
        hand.Tip=hand.AimTip=CockpitLayout.Location(0);
        Check(tests.Step(hand,other,command,0)==null,"gripped hand touched EXIT");
        hand.Held=false; hand.Down=true; hand.TriggerEdge=hand.TriggerDown=false; hand.Previous=hand.PreviousAim=hand.Tip;
        tests.Advance(); tests.Step(hand,other,command,0);
        tests.Advance(); Check(tests.Step(hand,other,command,0)==null,"dwell exit");
        hand.TriggerDown=hand.TriggerEdge=true;
        Check(tests.Step(hand,other,command,0)==command.Interact,"click exit");
        Check(tests.Step(hand,other,command,0)==null,"repeated contact");
        tests.Reset();
        CockpitLayout.ThirdPerson=true;
        for(int keyId=9;keyId<=19;keyId++) {
            tests.Advance();
            hand.TriggerEdge=hand.TriggerDown=false;
            hand.Down=false; hand.Aimed=keyId;
            Check(tests.Step(hand,other,command,0)==null && tests.Hot==-1,"external requires grip");
            hand.Down=true;
            Check(tests.Step(hand,other,command,0)==null && tests.Hot==keyId &&
                CockpitLayout.ToolbarHover==keyId && tests.Highlighted(hand),"external hover");
            hand.TriggerDown=hand.TriggerEdge=true;
            hand.Aimed=keyId+1;
            Check(tests.Step(hand,other,command,0)==null,"moving onto neighbour cannot activate");
            hand.Aimed=keyId;
            hand.TriggerEdge=hand.TriggerDown=false;
            tests.Step(hand,other,command,0);
            hand.TriggerEdge=hand.TriggerDown=true;
            var clicked=tests.Step(hand,other,command,0);
            Check(clicked!=null && CockpitLayout.ToolbarHover==-1,"external click");
            if(keyId==9 || keyId==10) Check(tests.PageDirection==(keyId==9?1:-1),"end arrows change pages");
            hand.TriggerEdge=false;
            tests.Advance();
            Check(tests.Step(hand,other,command,0)==null && tests.Hot==-1,"external held trigger");
        }
        hand.TriggerEdge=hand.TriggerDown=false;
        hand.Held=true;
        tests.Step(hand,other,command,0);
        Check(tests.Hot==-1,"flight grip cannot hover external toolbar");
        hand.Held=false;
        hand.Aimed=28;
        TileInfo.Current=new(new string[9],1,1);
        tests.Step(hand,other,command,0);
        hand.TriggerEdge=hand.TriggerDown=true;
        Check(tests.Step(hand,other,command,0)?.Name=="ae3a28dd-2dcf-48c5-b4f1-83fdedc39ebc","external empty hands");
        CockpitLayout.ThirdPerson=false;
        tests.Reset();

    }
    Check(Cabin.Center(.125f,.125f)==0,"neutral model");
    Check(MathF.Abs(Cabin.Center(.125f,.075f)-.05f)<.0001f,"offset model");
    Check(Cabin.Center(.125f,1f)==0,"camera transition");
    Check(Cabin.FromMarker(new(.125f,.24f,-.216f))=="Default","ambiguous chair");
    CockpitLayout.Seat="Passenger";
    var passenger=new CockpitLayout();
    passenger.Use(Cabin.For("Passenger"));
    var finger=new PilotHand();
    var off=new PilotHand{Valid=false};
    for(int i=0;i<=28;i++) {
        if(i==8) continue;
        passenger.Reset();
        finger.Tip=CockpitLayout.Location(i);
        passenger.Step(finger,off,null,0);
        Check(passenger.Hot is -1 or 8,"passenger sees buttons");
    }
    passenger.Reset();
    finger.Previous=finger.Tip=CockpitLayout.Location(8);
    passenger.Step(finger,off,null,0); passenger.Advance();
    Check(passenger.Step(finger,off,null,0)==null,"passenger hover");
    finger.TriggerEdge=finger.TriggerDown=true;
    Check(passenger.Step(finger,off,null,0)?.Name=="72e61d01-ce14-41e2-968c-6518a35e5235","passenger exit");
    return n+" cabin checks passed";
 }
}
'@
# Reuse production target geometry and hit logic, isolating only the game, clock and storage.
$header=$layout.Substring($layout.IndexOf('internal sealed class CockpitLayout'))
$header=$header.Substring(0,$header.IndexOf('    private static InputActionDefinition? Action('))
$extra=@'
 internal int Hot=>_hot;
 private long _now=1000;
 internal void Advance()=>_now+=850;
 internal void Use(Cabin c){ _cabin=c; SetTrim(Vector3.Zero); }
 private static void Save(){}
 private static InputActionDefinition Action(string id)=>new(id);
'@
$logic=$layout.Substring($layout.IndexOf('    private sealed record StripShift('))
$logic=$logic.Substring(0,$logic.IndexOf('    private static void Save()'))
$step=$layout.Substring($layout.IndexOf('    internal static volatile bool CameraOverride'))
$step=$step.Substring(0,$step.IndexOf('    internal void Draw(')).Replace('Environment.TickCount64','_now')
$reset=$layout.Substring($layout.IndexOf('    internal void Reset()'))
$reset=$reset.Substring(0,$reset.IndexOf('    internal void Learn('))
$press=Get-Content -Raw -LiteralPath (Join-Path $dir 'FingerPress.cs')
$keys=Get-Content -Raw -LiteralPath (Join-Path $dir 'ToolbarInput.cs')
$cue=Get-Content -Raw -LiteralPath (Join-Path $dir 'FlightCue.cs')
$source=$stub+"`n"+$keys.Substring($keys.IndexOf('internal sealed class ToolbarInput'))+"`n"+$cue.Substring($cue.IndexOf('internal readonly record struct FlightCue'))+"`n"+$press.Substring($press.IndexOf('internal sealed class FingerPress'))+"`n"+$cabin.Substring($cabin.IndexOf('internal sealed record Cabin'))+"`n"+$header+$extra+$logic+$reset+$step+"}"
$lower=Get-Content -Raw -LiteralPath (Join-Path $dir 'LowerHud.cs')
$source+="`n"+$lower.Substring($lower.IndexOf('internal static class LowerHud'))
$trigger=Get-Content -Raw -LiteralPath (Join-Path $dir 'GripGesture.cs')
$source+="`n"+$trigger.Substring($trigger.IndexOf('internal sealed class TriggerGate'))
$brake=Get-Content -Raw -LiteralPath (Join-Path $dir 'ThrottleBrake.cs')
$source+="`n"+$brake.Substring($brake.IndexOf('internal sealed class ThrottleBrake'))
$build=Get-Content -Raw -LiteralPath (Join-Path $dir 'BuildInput.cs')
$source+="`n"+$build.Substring($build.IndexOf('internal sealed class BuildInput'))
$hint=Get-Content -Raw -LiteralPath (Join-Path $dir 'GripHelp.cs')
$source+="`n"+$hint.Substring($hint.IndexOf('internal sealed class GripReminder'))
$park=Get-Content -Raw -LiteralPath (Join-Path $dir 'ParkingShortcut.cs')
$source+="`n"+$park.Substring($park.IndexOf('internal static class ParkingShortcut')).Replace('[HarmonyPrefix]','')
$font=Get-Content -Raw -LiteralPath (Join-Path $dir 'SmoothFont.cs')
$source+="`n"+$font.Substring($font.IndexOf('internal static class SmoothFont'))
$status=Get-Content -Raw -LiteralPath (Join-Path $dir 'SuitPanel.cs')
$instruments=Get-Content -Raw -LiteralPath (Join-Path $dir 'CockpitInstruments.cs')
$target=Get-Content -Raw -LiteralPath (Join-Path $dir 'MenuReticle.cs')
$source+="`n"+$instruments.Substring($instruments.IndexOf('internal sealed record TileInfo')).Split('[HarmonyPatch]')[0]
$source+="`n"+$status.Substring($status.IndexOf('internal sealed record SuitInfo'),$status.IndexOf('    private VROverlay')-$status.IndexOf('internal sealed record SuitInfo')).Replace(' : IDisposable','')
$source+=$status.Substring($status.IndexOf('    internal static void Draw'),$status.IndexOf('    public void Dispose')-$status.IndexOf('    internal static void Draw'))+"}`n"
$source+="internal static class MenuReticle {" + $target.Substring($target.IndexOf('    internal static uint[] Draw'))
$pilot=Get-Content -Raw -LiteralPath (Join-Path $dir 'PilotModel.cs')
$source+="`ninternal sealed partial class PilotModel {`n"
$source+=$pilot.Substring($pilot.IndexOf('    private static readonly ColorSRGB Carbon'),$pilot.IndexOf('    internal void Begin(')-$pilot.IndexOf('    private static readonly ColorSRGB Carbon'))
$source+=$pilot.Substring($pilot.IndexOf('    private void Face('))
foreach ($filename in 'PilotSymbols.cs','ShipHud.cs') {
    $part=Get-Content -Raw -LiteralPath (Join-Path $dir $filename)
    $source+="`n"+$part.Substring($part.IndexOf('internal sealed partial class PilotModel'))
}
foreach($pair in 'Up:UnitY','Right:UnitX','Forward:-Z','Backward:UnitZ','Down:-Y','Left:-X'){
 $old,$new=$pair.Split(':')
 $value=if($new.StartsWith('-')){"(-Vector3.Unit"+$new.Substring(1)+")"}else{"Vector3.$new"}
 $source=$source.Replace("Vector3.$old",$value)
}
Add-Type -TypeDefinition $source -IgnoreWarnings -WarningAction SilentlyContinue
[HaxVR.Client.Core.Render.SwitchChecks]::Run()
