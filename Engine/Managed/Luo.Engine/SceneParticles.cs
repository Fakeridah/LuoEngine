using System.Numerics;

namespace Luo.Engine;

public enum SceneParticleBlend { Alpha=0, Additive=1 }
public enum SceneParticleSpace { World=0, Local=1 }
public enum SceneParticleShape { Point=0, Box=1, Sphere=2, Cone=3, Circle=4 }
public enum SceneParticleAlignment { Camera=0, Velocity=1, Fixed=2 }
public enum SceneParticleOutput { Billboard=0, Mesh=1 }
public enum SceneParticleSubEmitterTrigger { None=0, Death=1, Collision=2, NormalizedTime=3 }
public enum SceneParticleForceType { Directional=0, Attract=1, Repel=2, Vortex=3 }
public readonly record struct SceneParticleForceField(SceneParticleForceType Type,Vector3 Position,
    Vector3 Direction,float Strength,float Radius=0);

public readonly record struct SceneParticle(Vector3 Position, Vector2 Size, Vector4 Color,
    float RotationRadians=0, Vector4? Uv=null);
public sealed record SceneParticleBatch(IReadOnlyList<SceneParticle> Particles, string? Texture=null,
    SceneParticleBlend Blend=SceneParticleBlend.Alpha);
public readonly record struct ParticleRange(float Min, float Max)
{
    internal float Sample(Random random) => Min+(Max-Min)*random.NextSingle();
    internal bool Valid => float.IsFinite(Min) && float.IsFinite(Max) && Min<=Max;
}
public readonly record struct ParticleBurst(float TimeSeconds, int Count,int MinCount=0,int MaxCount=0);
public readonly record struct ParticleCurveKey(float Time, float Value);

// Piecewise-linear values in normalized particle lifetime.
public sealed class ParticleCurve
{
    private readonly ParticleCurveKey[] keys;
    public static ParticleCurve Constant(float value) => new(new(0,value),new(1,value));
    public ParticleCurve(params ParticleCurveKey[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if(keys.Length==0) throw new ArgumentException("A particle curve needs a key.",nameof(keys));
        this.keys=(ParticleCurveKey[])keys.Clone();
        float last=-1;
        foreach(var key in this.keys)
        {
            if(!float.IsFinite(key.Time) || !float.IsFinite(key.Value) ||
               key.Time<0 || key.Time>1 || key.Time<=last)
                throw new ArgumentException("Particle curve times must increase from 0 to 1.",nameof(keys));
            last=key.Time;
        }
    }
    public float Evaluate(float t)
    {
        if(!float.IsFinite(t)) throw new ArgumentOutOfRangeException(nameof(t));
        if(t<=keys[0].Time) return keys[0].Value;
        for(int i=1;i<keys.Length;i++)
            if(t<=keys[i].Time)
                {
                float a=(t-keys[i-1].Time)/(keys[i].Time-keys[i-1].Time);
                return keys[i-1].Value+(keys[i].Value-keys[i-1].Value)*a;
            }
        return keys[^1].Value;
    }
}
public readonly record struct ParticleColorKey(float Time, Vector4 Color);
public readonly record struct ParticleAlphaKey(float Time, float Alpha);
public sealed class ParticleGradient
{
    private readonly ParticleColorKey[] colorKeys;
    private readonly ParticleAlphaKey[] alphaKeys;
    public static ParticleGradient White => new(new ParticleColorKey[] { new(0,Vector4.One),new(1,Vector4.One) });
    internal static bool ValidColor(Vector4 c) => float.IsFinite(c.X) && float.IsFinite(c.Y) &&
        float.IsFinite(c.Z) && float.IsFinite(c.W) && c.X>=0 && c.Y>=0 && c.Z>=0 && c.W>=0 && c.W<=1;
    public ParticleGradient(params ParticleColorKey[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if(keys.Length==0) throw new ArgumentException("A particle gradient needs a key.",nameof(keys));
        colorKeys=(ParticleColorKey[])keys.Clone();
        float last=-1;
        foreach(var key in colorKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last || !ValidColor(key.Color))
                throw new ArgumentException("Invalid particle gradient key.",nameof(keys));
            last=key.Time;
        }
        alphaKeys=colorKeys.Select(k=>new ParticleAlphaKey(k.Time,k.Color.W)).ToArray();
    }
    public ParticleGradient(IReadOnlyList<ParticleColorKey> colors,IReadOnlyList<ParticleAlphaKey> alphas)
    {
        ArgumentNullException.ThrowIfNull(colors); ArgumentNullException.ThrowIfNull(alphas);
        if(colors.Count==0 || alphas.Count==0) throw new ArgumentException("A gradient needs color and alpha keys.");
        colorKeys=colors.ToArray(); alphaKeys=alphas.ToArray();
        float last=-1;
        foreach(var key in colorKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last ||
               !float.IsFinite(key.Color.X) || !float.IsFinite(key.Color.Y) || !float.IsFinite(key.Color.Z) ||
               key.Color.X<0 || key.Color.Y<0 || key.Color.Z<0)
                throw new ArgumentException("Invalid particle color key.",nameof(colors));
            last=key.Time;
        }
        last=-1;
        foreach(var key in alphaKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last ||
               !float.IsFinite(key.Alpha) || key.Alpha<0 || key.Alpha>1)
                throw new ArgumentException("Invalid particle alpha key.",nameof(alphas));
            last=key.Time;
        }
    }
    public Vector4 Evaluate(float t)
    {
        if(!float.IsFinite(t)) throw new ArgumentOutOfRangeException(nameof(t));
        Vector3 rgb=EvaluateColor(t); float alpha=EvaluateAlpha(t);
        return new(rgb,alpha);
    }
    private Vector3 EvaluateColor(float t)
    {
        if(t<=colorKeys[0].Time) return new(colorKeys[0].Color.X,colorKeys[0].Color.Y,colorKeys[0].Color.Z);
        for(int i=1;i<colorKeys.Length;i++)
            if(t<=colorKeys[i].Time)
                return Vector3.Lerp(new(colorKeys[i-1].Color.X,colorKeys[i-1].Color.Y,colorKeys[i-1].Color.Z),
                    new(colorKeys[i].Color.X,colorKeys[i].Color.Y,colorKeys[i].Color.Z),
                    (t-colorKeys[i-1].Time)/(colorKeys[i].Time-colorKeys[i-1].Time));
        var c=colorKeys[^1].Color; return new(c.X,c.Y,c.Z);
    }
    private float EvaluateAlpha(float t)
    {
        if(t<=alphaKeys[0].Time) return alphaKeys[0].Alpha;
        for(int i=1;i<alphaKeys.Length;i++)
            if(t<=alphaKeys[i].Time)
                return alphaKeys[i-1].Alpha+(alphaKeys[i].Alpha-alphaKeys[i-1].Alpha)*
                    ((t-alphaKeys[i-1].Time)/(alphaKeys[i].Time-alphaKeys[i-1].Time));
        return alphaKeys[^1].Alpha;
    }
}
public sealed record SceneParticleEmitterSettings
{
    public float DurationSeconds { get; init; }=5;
    public float StartDelaySeconds { get; init; }
    public bool Loop { get; init; }=true;
    public float RatePerSecond { get; init; }=10;
    public IReadOnlyList<ParticleBurst> Bursts { get; init; }=Array.Empty<ParticleBurst>();
    public int MaxParticles { get; init; }=1024;
    public int Seed { get; init; }=1;
    public ParticleRange LifetimeSeconds { get; init; }=new(1,1);
    public ParticleRange Speed { get; init; }=new(1,1);
    public Vector3 InitialVelocity { get; init; }=Vector3.UnitZ;
    public bool UseSpeedRange { get; init; }=true;
    public bool UseLifetimeRange { get; init; }=true;
    public bool SimulationPaused { get; init; }
    public float VelocityDivergenceRadians { get; init; }
    public ParticleRange RotationRadians { get; init; }=new(0,0);
    public ParticleRange AngularSpeedRadians { get; init; }=new(0,0);
    public Vector2 StartSize { get; init; }=Vector2.One;
    public ParticleRange StartSizeRange { get; init; }=new(0,0);
    public Vector4 StartColor { get; init; }=Vector4.One;
    public ParticleCurve SizeOverLife { get; init; }=ParticleCurve.Constant(1);
    public ParticleGradient ColorOverLife { get; init; }=ParticleGradient.White;
    public Vector3 Gravity { get; init; }
    public Vector3 Force { get; init; }
    public IReadOnlyList<SceneParticleForceField> ForceFields { get; init; }=Array.Empty<SceneParticleForceField>();
    public Vector3 VelocityOverLife { get; init; }
    public float Drag { get; init; }
    public float TurbulenceIntensity { get; init; }
    public float TurbulenceFrequency { get; init; }=1;
    public uint? SubEmitterId { get; init; }
    public int SubEmitterCount { get; init; }
    public SceneParticleSubEmitterTrigger SubEmitterTrigger { get; init; }
    public float SubEmitterTime { get; init; }=1;
    public Vector4 CollisionPlane { get; init; }
    public float CollisionBounce { get; init; }=1;
    public Matrix4x4 EmitterTransform { get; init; }=Matrix4x4.Identity;
    public SceneParticleSpace Space { get; init; }=SceneParticleSpace.World;
    public SceneParticleShape Shape { get; init; }=SceneParticleShape.Point;
    public Vector3 ShapeExtents { get; init; }=Vector3.One;
    public float ConeAngleRadians { get; init; }
    public SceneParticleAlignment Alignment { get; init; }=SceneParticleAlignment.Camera;
    public SceneParticleOutput Output { get; init; }=SceneParticleOutput.Billboard;
    public float SoftParticleFadeDistance { get; init; }
    public string? Texture { get; init; }
    public SceneParticleBlend Blend { get; init; }
    public int AtlasColumns { get; init; }=1;
    public int AtlasRows { get; init; }=1;
}

// Times and positions are in seconds and world or emitter-local units respectively.
// Spawn events are processed at their scheduled times, including when an update crosses a loop boundary.
public sealed class SceneParticleEmitter
{
    private sealed class Particle
    {
        public Vector3 Position, Velocity;
        public Vector2 Size;
        public double Birth, Lifetime;
        public float Rotation, AngularSpeed;
        public int Index;
    }
    private readonly SceneParticleEmitterSettings settings;
    private readonly ParticleBurst[] bursts;
    private readonly List<Particle> particles=new();
    private readonly PriorityQueue<Particle,double> expirations=new();
    private Random random;
    private double time;
    private long rateIndex, cycle;
    private int burstIndex;
    private bool emitting;
    public int Count => particles.Count;
    public bool IsEmitting => emitting;
    public bool IsAlive => emitting || particles.Count!=0;
    public double TimeSeconds => time;
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static bool Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool Finite(Vector4 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) &&
        float.IsFinite(v.Z) && float.IsFinite(v.W);
    public SceneParticleEmitter(SceneParticleEmitterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if(!float.IsFinite(settings.DurationSeconds) || settings.DurationSeconds<=0 ||
           !float.IsFinite(settings.StartDelaySeconds) || settings.StartDelaySeconds<0 ||
           !float.IsFinite(settings.RatePerSecond) || settings.RatePerSecond<0 || settings.RatePerSecond>100000 ||
           settings.MaxParticles<1 || settings.MaxParticles>262144 ||
           !settings.LifetimeSeconds.Valid || settings.LifetimeSeconds.Min<=0 ||
           !settings.Speed.Valid || !Finite(settings.InitialVelocity) || !float.IsFinite(settings.VelocityDivergenceRadians) ||
           settings.VelocityDivergenceRadians<0 || settings.VelocityDivergenceRadians>MathF.PI ||
           !settings.RotationRadians.Valid || !settings.AngularSpeedRadians.Valid ||
           !Finite(settings.StartSize) || settings.StartSize.X<=0 || settings.StartSize.Y<=0 ||
           !settings.StartSizeRange.Valid ||
           ((settings.StartSizeRange.Min!=0 || settings.StartSizeRange.Max!=0) && settings.StartSizeRange.Min<=0) ||
           !ParticleGradient.ValidColor(settings.StartColor) || !Finite(settings.Gravity) || !Finite(settings.Force) ||
           !Finite(settings.VelocityOverLife) || !float.IsFinite(settings.Drag) || settings.Drag<0 ||
           settings.ForceFields is null || settings.ForceFields.Count>4 ||
           settings.ForceFields.Any(f=>!Enum.IsDefined(f.Type) || !Finite(f.Position) || !Finite(f.Direction) ||
               !float.IsFinite(f.Strength) || !float.IsFinite(f.Radius) || f.Radius<0 ||
               ((f.Type is SceneParticleForceType.Directional or SceneParticleForceType.Vortex) &&
                f.Direction.LengthSquared()<1e-12f)) ||
           !float.IsFinite(settings.TurbulenceIntensity) || settings.TurbulenceIntensity<0 ||
           !float.IsFinite(settings.TurbulenceFrequency) || settings.TurbulenceFrequency<0 ||
           (settings.SubEmitterId.HasValue && settings.SubEmitterId.Value>=1024) ||
           settings.SubEmitterCount<0 || settings.SubEmitterCount>262144 ||
           !Enum.IsDefined(settings.SubEmitterTrigger) ||
           (settings.SubEmitterTrigger!=SceneParticleSubEmitterTrigger.None && !settings.SubEmitterId.HasValue) ||
           !float.IsFinite(settings.SubEmitterTime) || settings.SubEmitterTime<0 || settings.SubEmitterTime>1 ||
           !Finite(settings.CollisionPlane) || !float.IsFinite(settings.CollisionBounce) ||
           settings.CollisionBounce<0 || settings.CollisionBounce>1 ||
           !FiniteMatrix(settings.EmitterTransform) ||
           !Finite(settings.ShapeExtents) || settings.ShapeExtents.X<0 || settings.ShapeExtents.Y<0 || settings.ShapeExtents.Z<0 ||
           !float.IsFinite(settings.ConeAngleRadians) || settings.ConeAngleRadians<0 || settings.ConeAngleRadians>MathF.PI ||
           !Enum.IsDefined(settings.Alignment) || !Enum.IsDefined(settings.Output) ||
           !float.IsFinite(settings.SoftParticleFadeDistance) ||
           settings.SoftParticleFadeDistance<0 ||
           !Enum.IsDefined(settings.Space) || !Enum.IsDefined(settings.Shape) || !Enum.IsDefined(settings.Blend) ||
           settings.AtlasColumns<1 || settings.AtlasRows<1 || (long)settings.AtlasColumns*settings.AtlasRows>65536 ||
           settings.SizeOverLife is null || settings.ColorOverLife is null || settings.Bursts is null)
            throw new ArgumentException("Invalid particle emitter settings.",nameof(settings));
        this.settings=settings;
        bursts=settings.Bursts.OrderBy(b=>b.TimeSeconds).ToArray();
        foreach(var b in bursts)
            if(!float.IsFinite(b.TimeSeconds) || b.TimeSeconds<0 || b.TimeSeconds>=settings.DurationSeconds ||
               b.Count<0 || b.MinCount<0 || b.MaxCount<0 ||
               (b.MaxCount==0 && (b.MinCount!=0 || b.Count<0)) ||
               (b.MaxCount>0 && (b.Count!=0 || b.MinCount>b.MaxCount || b.MaxCount>262144)))
                throw new ArgumentException("Invalid particle burst.",nameof(settings));
        random=new(settings.Seed);
        Restart();
    }
    public void Restart()
    {
        particles.Clear(); expirations.Clear(); random=new(settings.Seed); time=0; rateIndex=1; cycle=0; burstIndex=0; emitting=true;
    }
    public void Stop(bool clear=false)
    {
        emitting=false;
        if(clear) { particles.Clear(); expirations.Clear(); }
    }
    private double RateTime => settings.RatePerSecond>0
        ? settings.StartDelaySeconds+rateIndex/(double)settings.RatePerSecond : double.PositiveInfinity;
    private double BurstTime => bursts.Length==0 || (!settings.Loop && cycle>0) ? double.PositiveInfinity :
        settings.StartDelaySeconds+cycle*(double)settings.DurationSeconds+bursts[burstIndex].TimeSeconds;
    private bool InEmission(double t) => settings.Loop || t<=settings.StartDelaySeconds+(double)settings.DurationSeconds+1e-9;
    public void Advance(double seconds, Matrix4x4 localToWorld) =>
        Advance(seconds,localToWorld,localToWorld);

    // Interpolate emitter poses at each scheduled birth when the emitter moves during an update.
    public void Advance(double seconds, Matrix4x4 from, Matrix4x4 to)
    {
        if(!double.IsFinite(seconds) || seconds<0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if(!FiniteMatrix(from) || !FiniteMatrix(to)) throw new ArgumentException("Invalid emitter transform.");
        bool interpolate=from!=to && settings.Space==SceneParticleSpace.World && seconds>0;
        Vector3 scaleA=Vector3.One,scaleB=Vector3.One,posA=Vector3.Zero,posB=Vector3.Zero;
        Quaternion rotA=Quaternion.Identity,rotB=Quaternion.Identity;
        if(interpolate && (!Matrix4x4.Decompose(from,out scaleA,out rotA,out posA) ||
                           !Matrix4x4.Decompose(to,out scaleB,out rotB,out posB)))
            throw new ArgumentException("Moving emitter transforms must be decomposable.");
        double start=time;
        Matrix4x4 Pose(double at)
        {
            if(!interpolate) return to;
            float t=(float)Math.Clamp((at-start)/seconds,0,1);
            return Matrix4x4.CreateScale(Vector3.Lerp(scaleA,scaleB,t)) *
                Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rotA,rotB,t)) *
                Matrix4x4.CreateTranslation(Vector3.Lerp(posA,posB,t));
        }
        double end=time+seconds;
        if(!double.IsFinite(end)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if(emitting)
        {
            // Bound work for an accidentally enormous time jump before changing the simulation.
            double emissionSpan=settings.Loop ? seconds :
                Math.Max(0,Math.Min(end,settings.StartDelaySeconds+(double)settings.DurationSeconds)-
                           Math.Max(time,(double)settings.StartDelaySeconds));
            double events=emissionSpan*settings.RatePerSecond+
                (emissionSpan/settings.DurationSeconds+2)*bursts.Length;
            if(events>1000000) throw new ArgumentOutOfRangeException(nameof(seconds),"Advance in smaller intervals.");
            while(true)
            {
                double rate=RateTime, burst=BurstTime, next=Math.Min(rate,burst);
                if(next>end+1e-9 || !InEmission(next)) break;
                Step(Math.Max(0,next-time)); time=next;
                // Bursts precede rate emissions at the same instant.
                if(burst<=next+1e-9)
                {
                    var burstDef=bursts[burstIndex];
                    int count=burstDef.MaxCount>0 ? random.Next(burstDef.MinCount,burstDef.MaxCount+1) : burstDef.Count;
                    Spawn(count,Pose(next));
                    if(++burstIndex==bursts.Length) { burstIndex=0; cycle++; }
                }
                if(rate<=next+1e-9) { Spawn(1,Pose(next)); rateIndex++; }
            }
            if(!settings.Loop && end>=settings.StartDelaySeconds+(double)settings.DurationSeconds) emitting=false;
        }
        Step(Math.Max(0,end-time)); time=end;
    }
    private void Step(double dt)
    {
        double until=time+dt;
        while(expirations.TryPeek(out Particle? p,out double expiry) && expiry<=until+1e-9)
        {
            expirations.Dequeue();
            int index=p.Index, last=particles.Count-1;
            if(index!=last) { particles[index]=particles[last]; particles[index].Index=index; }
            particles.RemoveAt(last);
        }
    }
    private Vector3 UnitSphere()
    {
        float z=2*random.NextSingle()-1, a=2*MathF.PI*random.NextSingle();
        float r=MathF.Sqrt(MathF.Max(0,1-z*z));
        return new(r*MathF.Cos(a),r*MathF.Sin(a),z);
    }
    private void Spawn(int count,Matrix4x4 transform)
    {
        int n=Math.Min(count,settings.MaxParticles-particles.Count);
        for(int i=0;i<n;i++)
        {
            Vector3 pos=Vector3.Zero,dir=Vector3.UnitZ;
            switch(settings.Shape)
            {
                case SceneParticleShape.Box:
                    pos=new(2*random.NextSingle()-1,2*random.NextSingle()-1,2*random.NextSingle()-1);
                    pos*=settings.ShapeExtents; break;
                case SceneParticleShape.Sphere:
                    dir=UnitSphere(); pos=dir*MathF.Cbrt(random.NextSingle())*settings.ShapeExtents; break;
                case SceneParticleShape.Cone:
                    float cos=1-random.NextSingle()*(1-MathF.Cos(settings.ConeAngleRadians));
                    float angle=2*MathF.PI*random.NextSingle(), sin=MathF.Sqrt(MathF.Max(0,1-cos*cos));
                    dir=new(sin*MathF.Cos(angle),sin*MathF.Sin(angle),cos);
                    pos=new Vector3(dir.X,dir.Y,0)*settings.ShapeExtents; break;
                case SceneParticleShape.Circle:
                    float radius=MathF.Sqrt(random.NextSingle())*settings.ShapeExtents.X;
                    float theta=2*MathF.PI*random.NextSingle();
                    pos=new(radius*MathF.Cos(theta),radius*MathF.Sin(theta),0); break;
            }
            Vector3 velocity=dir*settings.Speed.Sample(random);
            if(settings.Space==SceneParticleSpace.World)
            {
                pos=Vector3.Transform(pos,transform);
                var rotated=Vector3.TransformNormal(velocity,transform);
                float length=rotated.Length();
                velocity=length>1e-8f ? rotated*(velocity.Length()/length) : Vector3.Zero;
            }
            var p=new Particle { Position=pos, Velocity=velocity, Size=settings.StartSize, Birth=time,
                Lifetime=settings.LifetimeSeconds.Sample(random), Rotation=settings.RotationRadians.Sample(random),
                AngularSpeed=settings.AngularSpeedRadians.Sample(random), Index=particles.Count };
            particles.Add(p); expirations.Enqueue(p,p.Birth+p.Lifetime);
        }
    }
    private static bool FiniteMatrix(Matrix4x4 m) =>
        float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)&&
        float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)&&
        float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)&&
        float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);
    public SceneParticleBatch BuildBatch(Matrix4x4 localToWorld)
    {
        if(!FiniteMatrix(localToWorld)) throw new ArgumentException("Invalid emitter transform.",nameof(localToWorld));
        var result=new SceneParticle[particles.Count];
        int cells=settings.AtlasColumns*settings.AtlasRows;
        for(int i=0;i<result.Length;i++)
        {
            var p=particles[i]; double age=Math.Max(0,time-p.Birth);
            float life=(float)Math.Clamp(age/p.Lifetime,0,1), dt=(float)age;
            float size=MathF.Max(0,settings.SizeOverLife.Evaluate(life));
            int cell=Math.Min(cells-1,(int)(life*cells));
            Vector4 uv=new((cell%settings.AtlasColumns)/(float)settings.AtlasColumns,
                (cell/settings.AtlasColumns)/(float)settings.AtlasRows,
                1f/settings.AtlasColumns,1f/settings.AtlasRows);
            Vector3 position=p.Position+p.Velocity*dt+settings.Gravity*(.5f*dt*dt);
            Vector3 pos=settings.Space==SceneParticleSpace.Local ? Vector3.Transform(position,localToWorld) : position;
            // The renderer requires positive dimensions. A zero-size particle is omitted below.
            result[i]=new(pos,p.Size*size,settings.StartColor*settings.ColorOverLife.Evaluate(life),p.Rotation+p.AngularSpeed*dt,uv);
        }
        return new(result.Where(p=>p.Size.X>0 && p.Size.Y>0 && p.Color.W>0).ToArray(),settings.Texture,settings.Blend);
    }
}
