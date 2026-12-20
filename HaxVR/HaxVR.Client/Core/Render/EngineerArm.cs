using Keen.VRage.Animation.Client.Animator;
using Keen.VRage.Animation.Client.Data;
using Keen.VRage.Animation.Client.IK;
using Keen.VRage.Animation.Client.Resources;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

internal sealed class EngineerArm
{
    private int _shoulder,_elbow,_wrist,_index;
    private Matrix _bind;
    private Vector3 _restShoulder;
    private int _clavicle;
    private float _length;
    private Skeleton? _skeleton;
    private readonly List<(int Bone,int Digit,RelativeTransform BindPose,Vector3 Axis,float Angle)> _joints=new();

    private void Resolve(Skeleton s, int side)
    {
        string suffix=side<0?"_L":"_R";
        int Bone(string name)=>s.GetBone(name+suffix).Index;
        _wrist=Bone("Wrist");
        _elbow=s.Bones[_wrist].Parent;
        _shoulder=s.Bones[_elbow].Parent;
        _index=Bone("IndexFinger4");
        var reference=new PoseContainer(s);
        Vector3 At(int i)=>reference.GetAbsolute(i).Translation;
        _clavicle=s.Bones[_shoulder].Parent;
        _restShoulder=reference.GetRelative(_shoulder).Position;
        _length=Vector3.Distance(At(_shoulder),At(_elbow))+Vector3.Distance(At(_elbow),At(_wrist));
        Vector3 forward=Vector3.Normalize(At(Bone("MiddleFinger1"))-At(_wrist));
        Vector3 up=Vector3.Normalize(At(Bone("IndexFinger1"))-At(Bone("PinkyFinger1")));
        Vector3 palm=Vector3.Normalize(Vector3.Cross(forward,up))*(-side);
        var basis=Matrix.CreateWorld(Vector3.Zero,forward,up);
        _bind=reference.GetAbsolute(_wrist).GetOrientation()*Matrix.Invert(basis);
        _joints.Clear();
        var thumbUp=Vector3.Normalize(Vector3.Cross(palm,forward))*(-side);
        var undo=Matrix.Identity;
        string[] names={"Thumb","Index","Middle","Ring","Pinky"};
        for (int i=0;i<5;i++)
        {
            for (int j=1;j<=3;j++)
            {
                string name=names[i]+"Finger";
                var bone=s.TryGetBone(name+j+suffix);
                var end=s.TryGetBone(name+(j+1)+suffix);
                if (bone==null || end==null) continue;
                int index=bone.Value.Index;
                var segment=At(end.Value.Index)-At(index);
                if (segment.LengthSquared()<.00000001f) continue;
                Vector3 swing;
                float angle;
                if (i==0)
                {
                    var goal=ThumbPose.Closed(j,forward,palm,thumbUp);
                    (swing,angle)=ThumbPose.Solve(j,segment,goal,ref undo);
                }
                else
                {
                    var v=Vector3.Cross(segment,palm);
                    if (v.LengthSquared()<.00000001f) continue;
                    swing=Vector3.Normalize(v);
                    angle=j==1?1.1f:j==2?1.35f:.82f;
                }
                var axis=Vector3.TransformNormal(swing,Matrix.Invert(reference.GetAbsolute(bone.Value.Parent)));
                _joints.Add((index,i,reference.GetRelative(index),axis,angle));
            }
        }
        _skeleton=s;
    }

    internal void Update(IRiggedAnimator rig, Matrix cockpitToModel, PilotHand hand)
    {
        if (!hand.Valid) { hand.Native=false; return; }
        if (!ReferenceEquals(_skeleton,rig.Skeleton)) Resolve(rig.Skeleton,hand.Side);
        var pose=rig.GetPose();
        var basis=hand.Pose*cockpitToModel;
        var wrist=basis.Translation-basis.Forward*.054f;
        // Work from a stable parent-relative attachment. Never add translation
        // to last frame's solved shoulder, even when the animator skips a tick.
        if (_clavicle>=0)
        {
            var shoulder=pose.GetAbsolute(_shoulder);
            float lean=VRRenderEngineComponent.Lean;
            var anchor=Vector3.Transform(_restShoulder,pose.GetAbsolute(_clavicle));
            anchor+=cockpitToModel.Forward*(lean*.86f)+cockpitToModel.Down*(lean*lean*.61f);
            var reach=wrist-anchor;
            float distance=reach.Length();
            if (distance>_length-.01f && distance>.01f)
                anchor+=reach*(Math.Clamp(distance-_length+.01f,0,.075f)/distance);
            shoulder.Translation=anchor;
            pose.SetAbsolute(_shoulder,shoulder);
        }
        var root=pose.GetAbsolute(_shoulder).Translation;
        var toward=wrist-root;
        var pole=Vector3.Cross(cockpitToModel.Down+cockpitToModel.Right*(.6f*hand.Side),toward);
        if (pole.LengthSquared()<.00001f) { hand.Native=false; return; }
        InverseKinematicsHelper.SolveTwoBonesIkPositionInPoseAndApply(pose,_shoulder,_elbow,_wrist,wrist,Vector3.Normalize(pole));
        var orientation=Quaternion.CreateFromRotationMatrix(_bind*basis.GetOrientation());
        InverseKinematicsHelper.SolveBoneOrientationInPoseAndApply(pose,_wrist,orientation);
        foreach (var j in _joints)
        {
            float angle=hand.Curl[j.Digit]*j.Angle;
            var rot=Quaternion.CreateFromAxisAngle(j.Axis,angle)*j.BindPose.Orientation;
            pose.SetRelative(j.Bone,new RelativeTransform(j.BindPose.Position,rot));
        }
        hand.RigTip=Vector3.Transform(pose.GetAbsolute(_index).Translation,Matrix.Invert(cockpitToModel));
        hand.Native=true;
    }
}
