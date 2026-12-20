param([string]$Game2Dir)
$ErrorActionPreference='Stop'
if (!$Game2Dir) {
    $finder=Join-Path $PSScriptRoot 'tools\find-game.ps1'
    $game=pwsh -NoProfile -ExecutionPolicy Bypass -File $finder
    if ($game -notmatch '^Steam\|([^|]+)\|') { throw 'Cannot locate SE2' }
    $Game2Dir=$Matches[1]
}
$models=Join-Path (Split-Path $Game2Dir -Parent) 'GameData\Vanilla\Content\Characters'
$thumb=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'HaxVR\HaxVR.Client\Core\Render\ThumbPose.cs')
$source=@'
using System;
using System.IO;
using System.Text;
using System.Numerics;
using Matrix=System.Numerics.Matrix4x4;
namespace TestGrip;
public static class RigTests
{
    public static int Run(string file)
    {
        // Read the rest transforms in place. Only rigs using the plugin's
        // wrist and four thumb markers can exercise native finger animation.
        using var stream=File.OpenRead(file);
        var bytes=new byte[Math.Min(stream.Length,65536)];
        stream.ReadExactly(bytes);
        int Offset(string name)
        {
            var key=Encoding.Unicode.GetBytes(name);
            int i=bytes.AsSpan().IndexOf(key);
            return i<4 || BitConverter.ToInt32(bytes,i-4)!=key.Length ? -1 : i+key.Length;
        }
        if (Offset("ThumbFinger1_L")<0) return 0;
        int checks=0;
        void Check(bool valid,string message)
        {
            if (!valid) throw new Exception(Path.GetFileName(file)+" "+message);
            checks++;
        }
        foreach(int side in new[]{-1,1})
        {
            string suffix=side<0?"_L":"_R";
            Matrix Bone(string name)
            {
                int offset=Offset(name+suffix);
                Check(offset>=0,"missing "+name+suffix);
                float F(int n)=>BitConverter.ToSingle(bytes,offset+4+n*4);
                return new Matrix(F(0),F(1),F(2),F(3), F(4),F(5),F(6),F(7),
                    F(8),F(9),F(10),F(11), F(12),F(13),F(14),F(15));
            }
            var forward=Vector3.Normalize(Bone("MiddleFinger1").Translation);
            var index=Bone("IndexFinger1").Translation;
            var up=Vector3.Normalize(index-Bone("PinkyFinger1").Translation);
            var palm=Vector3.Normalize(Vector3.Cross(forward,up))*(-side);
            up=Vector3.Normalize(Vector3.Cross(palm,forward))*(-side);
            var local=new Matrix[4];
            var bind=new Matrix[4];
            for(int j=0;j<4;j++)
            {
                local[j]=Bone("ThumbFinger"+(j+1));
                bind[j]=j==0?local[j]:local[j]*bind[j-1];
            }
            var undo=Matrix.Identity;
            var axes=new Vector3[3];
            var angles=new float[3];
            for(int j=0;j<3;j++)
            {
                var segment=bind[j+1].Translation-bind[j].Translation;
                var goal=ThumbPose.Closed(j+1,forward,palm,up);
                var swing=ThumbPose.Solve(j+1,segment,goal,ref undo);
                Matrix.Invert(j==0?Matrix.Identity:bind[j-1],out var inv);
                axes[j]=Vector3.TransformNormal(swing.Axis,inv);
                angles[j]=swing.Angle;
            }
            for(int step=0;step<=10;step++)
            {
                float grip=step/10f;
                var parent=Matrix.Identity;
                var tip=Vector3.Zero;
                var glove=Vector3.Zero;
                for(int j=0;j<4;j++)
                {
                    var bone=local[j];
                    if (j<3)
                    {
                        var q=Quaternion.CreateFromAxisAngle(axes[j],angles[j]*grip)*
                              Quaternion.CreateFromRotationMatrix(bone);
                        bone=Matrix.CreateFromQuaternion(q);
                        bone.Translation=local[j].Translation;
                    }
                    parent=bone*parent;
                    var point=parent.Translation;
                    if (j>0)
                    {
                        var link=point-tip;
                        var rest=bind[j].Translation-bind[j-1].Translation;
                        Check(Math.Abs(link.Length()-rest.Length())<.0001f,"link length");
                        Check(Vector3.Dot(link,forward)>0,"backward thumb "+suffix+" joint "+j+" grip "+grip);
                        var fallback=ThumbPose.Glove(j,forward,palm,up,grip);
                        Check(Vector3.Dot(fallback,forward)>0,"backward glove");
                        glove+=fallback;
                        if (step==10 && j==3)
                        {
                            Check(Vector3.Dot(link,palm)<0 && Vector3.Dot(link,up)<0,"tip must wrap toward fingers");
                            Check(Vector3.Dot(fallback,palm)<0 && Vector3.Dot(fallback,up)<0,"glove tip");
                        }
                    }
                    tip=point;
                }
                if (step==0) Check(Vector3.Distance(tip,bind[3].Translation)<.0001f,"open pose");
                if (step==10)
                {
                    Check(Vector3.Distance(tip,index)<Vector3.Distance(bind[3].Translation,index),"closer to index");
                    Check(Vector3.Dot(tip-bind[0].Translation,palm)>.01f,"wrap around handle");
                    Check(Vector3.Dot(glove,up)<0,"glove folds down");
                }
            }
        }
        return checks;
    }
}
'@
$source+="`n"+$thumb.Substring($thumb.IndexOf('internal static class ThumbPose')).Replace('Vector3.Right','Vector3.UnitX')
Add-Type -TypeDefinition $source
$count=0
$rigs=0
foreach ($file in Get-ChildItem -LiteralPath $models -Recurse -File -Filter *.vrm | Where-Object FullName -Match 'Skeleton') {
    $results=[TestGrip.RigTests]::Run($file.FullName)
    if ($results -gt 0) { $rigs++; $count+=$results }
}
if (!$rigs) { throw 'No compatible engineer skeleton found' }
Write-Output "$count thumb checks passed across $rigs skeletons"
