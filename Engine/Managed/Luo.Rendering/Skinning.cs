using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Blittable layout matching LuoSkinnedVertex. Weights are normalized on upload.
[StructLayout(LayoutKind.Sequential)]
public struct SkinVertex
{
    public Vector3 Position, Normal;
    public Vector2 UV;
    public uint Joint0, Joint1, Joint2, Joint3;
    public Vector4 Weights;
}

// Bones are in parent-first order. All transforms use System.Numerics row-vector order.
public sealed class SkinSkeleton
{
    private readonly int[] parents;
    private readonly Matrix4x4[] inverseBind, restLocal;
    public int BoneCount => parents.Length;
    internal static bool Finite(Matrix4x4 m) =>
        float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M13) && float.IsFinite(m.M14) &&
        float.IsFinite(m.M21) && float.IsFinite(m.M22) && float.IsFinite(m.M23) && float.IsFinite(m.M24) &&
        float.IsFinite(m.M31) && float.IsFinite(m.M32) && float.IsFinite(m.M33) && float.IsFinite(m.M34) &&
        float.IsFinite(m.M41) && float.IsFinite(m.M42) && float.IsFinite(m.M43) && float.IsFinite(m.M44);
    private static bool Transform(Matrix4x4 m) => Finite(m) && MathF.Abs(m.M14)<1e-5f &&
        MathF.Abs(m.M24)<1e-5f && MathF.Abs(m.M34)<1e-5f && MathF.Abs(m.M44-1)<1e-5f &&
        Matrix4x4.Invert(m,out var inverse) && Finite(inverse);
    public SkinSkeleton(ReadOnlySpan<int> parents, ReadOnlySpan<Matrix4x4> inverseBind, ReadOnlySpan<Matrix4x4> restLocal)
    {
        if (parents.Length is < 1 or > 128 || inverseBind.Length != parents.Length || restLocal.Length != parents.Length)
            throw new ArgumentException("Invalid skeleton dimensions.");
        for (int i=0;i<parents.Length;++i)
            if (parents[i] < -1 || parents[i] >= i || !Transform(inverseBind[i]) || !Transform(restLocal[i]))
                throw new ArgumentException("Invalid skeleton hierarchy or transform.");
        this.parents=parents.ToArray(); this.inverseBind=inverseBind.ToArray(); this.restLocal=restLocal.ToArray();
    }
    public void CopyRestLocal(Span<Matrix4x4> destination)
    {
        if (destination.Length < BoneCount) throw new ArgumentException("Pose buffer is too small.");
        restLocal.AsSpan().CopyTo(destination);
    }
    public void Evaluate(ReadOnlySpan<Matrix4x4> local, Span<Matrix4x4> palette)
    {
        if (local.Length != BoneCount || palette.Length < BoneCount) throw new ArgumentException("Invalid pose dimensions.");
        Span<Matrix4x4> global = stackalloc Matrix4x4[BoneCount];
        for (int i=0;i<BoneCount;++i)
        {
            if (!Transform(local[i])) throw new ArgumentException("Invalid local bone transform.");
            global[i] = parents[i] < 0 ? local[i] : local[i] * global[parents[i]];
            palette[i] = inverseBind[i] * global[i];
            if (!Finite(palette[i])) throw new ArgumentException("Bone transform overflow.");
        }
    }
}
public readonly record struct SkinKeyframe(float Time, Vector3 Translation, Quaternion Rotation, Vector3 Scale);
public sealed record SkinTrack(int Bone, SkinKeyframe[] Keys);

// Tracks contain local TRS values. Missing tracks retain the skeleton rest transform.
public sealed class SkinAnimationClip
{
    private readonly SkinTrack[] tracks;
    private readonly int boneCount;
    public float Duration { get; }
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    public SkinAnimationClip(int boneCount, float duration, IEnumerable<SkinTrack> tracks)
    {
        if (boneCount is < 1 or > 128 || !float.IsFinite(duration) || duration <= 0)
            throw new ArgumentException("Invalid animation dimensions.");
        this.boneCount=boneCount; Duration=duration;
        var copy = new List<SkinTrack>(); var used = new HashSet<int>();
        foreach (var track in tracks)
        {
            if (track.Bone<0 || track.Bone>=boneCount || !used.Add(track.Bone) || track.Keys.Length==0)
                throw new ArgumentException("Invalid or duplicate animation track.");
            var keys=(SkinKeyframe[])track.Keys.Clone(); float previous=-1;
            for (int i=0;i<keys.Length;++i)
            {
                var k=keys[i]; float length=k.Rotation.LengthSquared();
                if (!float.IsFinite(k.Time) || k.Time<0 || k.Time>duration || k.Time<=previous ||
                    !Finite(k.Translation) || !Finite(k.Scale) || k.Scale.X==0 || k.Scale.Y==0 || k.Scale.Z==0 ||
                    !float.IsFinite(length) || length<1e-12f) throw new ArgumentException("Invalid animation key.");
                keys[i]=k with { Rotation=Quaternion.Normalize(k.Rotation) }; previous=k.Time;
            }
            copy.Add(new SkinTrack(track.Bone,keys));
        }
        this.tracks=copy.ToArray();
    }
    public void Sample(SkinSkeleton skeleton, float time, bool loop, Span<Matrix4x4> palette)
    {
        if (skeleton.BoneCount != boneCount || !float.IsFinite(time)) throw new ArgumentException("Invalid animation sample.");
        time = loop ? ((time % Duration) + Duration) % Duration : Math.Clamp(time,0,Duration);
        Span<Matrix4x4> local=stackalloc Matrix4x4[boneCount]; skeleton.CopyRestLocal(local);
        foreach (var track in tracks)
        {
            var keys=track.Keys; int hi=Array.BinarySearch(keys,new SkinKeyframe(time,default,default,default),TimeComparer.Instance);
            if (hi<0) hi=~hi;
            SkinKeyframe a=keys[Math.Max(0,hi-1)], b=keys[Math.Min(hi,keys.Length-1)];
            float t=b.Time>a.Time ? Math.Clamp((time-a.Time)/(b.Time-a.Time),0,1) : 0;
            Vector3 translation=Vector3.Lerp(a.Translation,b.Translation,t), scale=Vector3.Lerp(a.Scale,b.Scale,t);
            Quaternion rotation=Quaternion.Slerp(a.Rotation,b.Rotation,t);
            local[track.Bone]=Matrix4x4.CreateScale(scale)*Matrix4x4.CreateFromQuaternion(rotation)*Matrix4x4.CreateTranslation(translation);
        }
        skeleton.Evaluate(local,palette);
    }
    private sealed class TimeComparer : IComparer<SkinKeyframe>
    {
        internal static readonly TimeComparer Instance=new();
        public int Compare(SkinKeyframe a,SkinKeyframe b) => a.Time.CompareTo(b.Time);
    }
}
