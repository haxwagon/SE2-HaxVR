using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

internal static class ThumbPose
{
    // Palm points into the grip, up runs from pinky to index. Oppose at
    // the base, reach along the handle and fold the pad back toward the fingers.
    internal static Vector3 Closed(int joint,Vector3 forward,Vector3 palm,Vector3 up)
        =>Vector3.Normalize(joint switch
        {
            1=>forward*.48f+palm*.86f+up*.12f,
            2=>forward*.88f+palm*.38f-up*.27f,
            _=>forward*.72f-palm*.54f-up*.45f
        });

    // Each direction above is absolute in the hand frame. Undo the rotations
    // already supplied by the parent joints before computing the local swing.
    internal static (Vector3 Axis,float Angle) Solve(int joint,Vector3 segment,Vector3 goal,ref Matrix undo)
    {
        var rest=Vector3.Normalize(segment);
        var target=Vector3.TransformNormal(goal,undo);
        var cross=Vector3.Cross(rest,target);
        float length=cross.Length();
        if (length<.00001f) return (Vector3.Right,0);
        var axis=cross/length;
        float limit=joint==1?.85f:joint==2?1.2f:1.05f;
        float angle=Math.Min(limit,MathF.Atan2(length,Vector3.Dot(rest,target)));
        undo=undo*Matrix.CreateFromAxisAngle(axis,-angle);
        return (axis,angle);
    }

    internal static Vector3 Glove(int joint,Vector3 forward,Vector3 palm,Vector3 up,float curl)
    {
        var rest=joint switch {
            1=>forward*.38f+palm*.72f+up*.58f,
            2=>forward*.78f+palm*.62f+up*.07f,
            _=>forward*.85f+palm*.52f+up*.04f
        };
        float length=joint==1?.038f:joint==2?.030f:.020f;
        return Vector3.Normalize(rest*(1-curl)+Closed(joint,forward,palm,up)*curl)*length;
    }
}
