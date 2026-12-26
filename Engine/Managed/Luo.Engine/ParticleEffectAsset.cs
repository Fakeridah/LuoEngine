using System.Numerics;
using System.Text.Json;

namespace Luo.Engine;

public enum ParticleEmitterInput { Rate=0, LineSegments=1, LineEnds=2, Impacts=3, Trail=4 }
public enum ParticleParameterTarget { RatePerSecond=0, SpeedMin=1, SpeedMax=2, SizeX=3, SizeY=4,
    ColorR=5, ColorG=6, ColorB=7, ColorA=8, GravityX=9, GravityY=10, GravityZ=11 }
public enum ParticleEffectEventAction { EmitBurst=0, Play=1, Stop=2, Pause=3, Resume=4, Restart=5 }
public sealed record ParticleParameterAsset(string Name,string Emitter,ParticleParameterTarget Target,float Default,float Min,float Max);
public sealed record ParticleEffectEvent(string Name,ParticleEffectEventAction Action,string? Emitter=null,uint Count=0);

public sealed record ParticleEffectAsset
{
    public string Name { get; init; }="";
    public int MaxInstances { get; init; }=16;
    public ParticleEmitterAsset[] Emitters { get; init; }=[];
    public ParticleParameterAsset[] Parameters { get; init; }=[];
    public ParticleEffectEvent[] Events { get; init; }=[];
    public string? SourceContract { get; init; }
    public JsonElement[] SourceParameters { get; init; }=[];
    public string[] CompatibilityNotes { get; init; }=[];

    public static ParticleEffectAsset Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream=File.OpenRead(path);
        return Load(stream);
    }
    public static ParticleEffectAsset Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var asset=JsonSerializer.Deserialize<ParticleEffectAsset>(stream,LuoJson.Options)
            ?? throw new InvalidDataException("Empty particle effect asset.");
        asset.Validate(); return asset;
    }
    public ParticleEffectAsset Validate()
    {
        if(string.IsNullOrWhiteSpace(Name) || MaxInstances<1 || MaxInstances>128 ||
           Emitters is null || Emitters.Length<1 || Emitters.Length>32 || Emitters.Any(e=>e is null) ||
           Parameters is null || Parameters.Length>128 || Parameters.Any(p=>p is null) ||
           Events is null || Events.Length>128 || Events.Any(e=>e is null) ||
           SourceParameters is null || CompatibilityNotes is null)
            throw new InvalidDataException("Invalid particle effect asset header.");
        var byName=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<Emitters.Length;i++)
            if(string.IsNullOrWhiteSpace(Emitters[i].Name) || !byName.TryAdd(Emitters[i].Name,i))
                throw new InvalidDataException("Particle emitter names must be nonempty and unique.");
        for(int i=0;i<Emitters.Length;i++)
        {
            var emitter=Emitters[i];
            if(emitter.Bursts is null || emitter.SizeOverLife is null || emitter.ColorOverLife is null ||
               emitter.AlphaOverLife is null || emitter.ForceFields is null)
                throw new InvalidDataException("Particle emitter arrays must be present.");
            if(!emitter.DurationRangeSeconds.Valid ||
               ((emitter.DurationRangeSeconds.Min!=0 || emitter.DurationRangeSeconds.Max!=0) &&
                emitter.DurationRangeSeconds.Min<=0))
                throw new InvalidDataException("Particle duration range must be positive or disabled.");
            if(emitter.SubEmitter is { } child && !byName.ContainsKey(child))
                throw new InvalidDataException($"Unknown child emitter '{child}' in '{Name}'.");
            if(!Enum.IsDefined(emitter.Input)) throw new InvalidDataException("Invalid particle emitter input.");
            if((emitter.Input is ParticleEmitterInput.LineSegments or ParticleEmitterInput.LineEnds or ParticleEmitterInput.Impacts or ParticleEmitterInput.Trail) &&
               (!float.IsFinite(emitter.LineWidth) || emitter.LineWidth<=0 ||
                !float.IsFinite(emitter.LineMarkerSize) || emitter.LineMarkerSize<=0 ||
                emitter.LineSubdivisions<1 || emitter.LineSubdivisions>64 || emitter.Space!=SceneParticleSpace.World ||
                !Enum.IsDefined(emitter.Output)))
                throw new InvalidDataException("Invalid line particle settings.");
            if((emitter.Input is ParticleEmitterInput.LineSegments or ParticleEmitterInput.LineEnds or ParticleEmitterInput.Trail) &&
               (emitter.UseSpeedRange || emitter.UseLifetimeRange))
                throw new InvalidDataException("Ribbon emitters must use zero velocity and one-step lifetimes.");
            if(emitter.Input==ParticleEmitterInput.Trail &&
               (!float.IsFinite(emitter.TrailLifetimeSeconds) || emitter.TrailLifetimeSeconds<=0 ||
                !float.IsFinite(emitter.TrailWidth) || emitter.TrailWidth<=0))
                throw new InvalidDataException("Invalid particle trail settings.");
            if(emitter.Input==ParticleEmitterInput.Impacts && emitter.InputCount==0)
                throw new InvalidDataException("Impact emitter count must be positive.");
            _=new SceneParticleEmitter(emitter.ToSettings(emitter.SubEmitter is null ? null : 0u));
        }
        var parameterNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var parameter in Parameters)
        {
            if(string.IsNullOrWhiteSpace(parameter.Name) || !parameterNames.Add(parameter.Name) ||
               string.IsNullOrWhiteSpace(parameter.Emitter) || !byName.ContainsKey(parameter.Emitter) || !Enum.IsDefined(parameter.Target) ||
               !float.IsFinite(parameter.Default) || !float.IsFinite(parameter.Min) || !float.IsFinite(parameter.Max) ||
               parameter.Min>parameter.Default || parameter.Default>parameter.Max)
                throw new InvalidDataException("Invalid particle parameter binding.");
            var emitter=Emitters[byName[parameter.Emitter]];
            bool invalidRange=parameter.Target switch
            {
                ParticleParameterTarget.RatePerSecond => parameter.Min<0 || parameter.Max>100000,
                ParticleParameterTarget.SizeX or ParticleParameterTarget.SizeY => parameter.Min<=0,
                ParticleParameterTarget.ColorA => parameter.Min<0 || parameter.Max>1,
                ParticleParameterTarget.SpeedMin => parameter.Max>emitter.Speed.Max,
                ParticleParameterTarget.SpeedMax => parameter.Min<emitter.Speed.Min,
                _ => false
            };
            if(invalidRange) throw new InvalidDataException("Particle parameter range violates its emitter contract.");
        }
        var eventNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var evt in Events)
            if(string.IsNullOrWhiteSpace(evt.Name) || !eventNames.Add(evt.Name) || !Enum.IsDefined(evt.Action) ||
               (evt.Action==ParticleEffectEventAction.EmitBurst &&
                (evt.Emitter is null || !byName.ContainsKey(evt.Emitter) || evt.Count==0 || evt.Count>262144)))
                throw new InvalidDataException("Invalid particle event binding.");
        var state=new byte[Emitters.Length]; var childLifetimes=new float[Emitters.Length];
        float Visit(int i)
        {
            if(state[i]==1) throw new InvalidDataException("Particle sub-emitter references must be acyclic.");
            if(state[i]==2) return EmitterLifetime(Emitters[i])+childLifetimes[i];
            state[i]=1;
            float child=Emitters[i].SubEmitter is { } name ? Visit(byName[name]) : 0;
            childLifetimes[i]=child; state[i]=2; return EmitterLifetime(Emitters[i])+child;
        }
        for(int i=0;i<Emitters.Length;i++) _=Visit(i);
        return this;
    }
    private static float EmitterLifetime(ParticleEmitterAsset emitter)=>
        Math.Max(emitter.LifetimeSeconds.Max,emitter.Input==ParticleEmitterInput.Trail ? emitter.TrailLifetimeSeconds : 0);
    public float MaximumCascadeLifetime
    {
        get
        {
            var byName=Emitters.Select((e,i)=>(e.Name,i)).ToDictionary(x=>x.Name,x=>x.i,StringComparer.OrdinalIgnoreCase);
            float Visit(int i,int depth)
            {
                if(depth>Emitters.Length) return 0;
                var e=Emitters[i];
                return EmitterLifetime(e)+(e.SubEmitter is { } name ? Visit(byName[name],depth+1) : 0);
            }
            return Enumerable.Range(0,Emitters.Length).Max(i=>Visit(i,0));
        }
    }
}

public sealed record ParticleEmitterAsset
{
    public string Name { get; init; }="Emitter";
    public ParticleEmitterInput Input { get; init; }
    public float DurationSeconds { get; init; }=1;
    public float StartDelaySeconds { get; init; }
    public bool Loop { get; init; }
    public float RatePerSecond { get; init; }
    public ParticleRange DurationRangeSeconds { get; init; }=new(0,0);
    public ParticleBurst[] Bursts { get; init; }=[];
    public int MaxParticles { get; init; }=1024;
    public int Seed { get; init; }=1;
    public ParticleRange LifetimeSeconds { get; init; }=new(1,1);
    public ParticleRange Speed { get; init; }=new(1,1);
    public Vector3 InitialVelocity { get; init; }=Vector3.UnitZ;
    public float VelocityDivergenceRadians { get; init; }
    public ParticleRange RotationRadians { get; init; }=new(0,0);
    public ParticleRange AngularSpeedRadians { get; init; }=new(0,0);
    public Vector2 StartSize { get; init; }=Vector2.One;
    public ParticleRange StartSizeRange { get; init; }=new(0,0);
    public Vector4 StartColor { get; init; }=Vector4.One;
    public ParticleCurveKey[] SizeOverLife { get; init; }=[new(0,1),new(1,1)];
    public ParticleColorKey[] ColorOverLife { get; init; }=[new(0,Vector4.One),new(1,Vector4.One)];
    public ParticleAlphaKey[] AlphaOverLife { get; init; }=[];
    public Vector3 Gravity { get; init; }
    public Vector3 Force { get; init; }
    public SceneParticleForceField[] ForceFields { get; init; }=[];
    public Vector3 VelocityOverLife { get; init; }
    public float Drag { get; init; }
    public float TurbulenceIntensity { get; init; }
    public float TurbulenceFrequency { get; init; }=1;
    public string? SubEmitter { get; init; }
    public int SubEmitterCount { get; init; }
    public SceneParticleSubEmitterTrigger SubEmitterTrigger { get; init; }
    public float SubEmitterTime { get; init; }=1;
    public Vector4 CollisionPlane { get; init; }
    public float CollisionBounce { get; init; }=1;
    public SceneParticleSpace Space { get; init; }
    public SceneParticleShape Shape { get; init; }
    public Vector3 ShapeExtents { get; init; }=Vector3.One;
    public float ConeAngleRadians { get; init; }
    public SceneParticleAlignment Alignment { get; init; }=SceneParticleAlignment.Camera;
    public SceneParticleOutput Output { get; init; }=SceneParticleOutput.Billboard;
    public float SoftParticleFadeDistance { get; init; }
    public string? Texture { get; init; }
    public SceneParticleBlend Blend { get; init; }
    public uint InputCount { get; init; }=1;
    public int AtlasColumns { get; init; }=1;
    public int AtlasRows { get; init; }=1;
    public bool UseSpeedRange { get; init; }=true;
    public bool UseLifetimeRange { get; init; }=true;
    public float LineWidth { get; init; }=0.07f;
    public float LineMarkerSize { get; init; }=0.18f;
    public int LineSubdivisions { get; init; }=8;
    public float TrailLifetimeSeconds { get; init; }=0.5f;
    public float TrailWidth { get; init; }=0.05f;

    internal SceneParticleEmitterSettings ToSettings(uint? subEmitterId,bool paused=false) => new()
    {
        DurationSeconds=DurationRangeSeconds.Max>0 ? DurationRangeSeconds.Max : DurationSeconds,
        StartDelaySeconds=StartDelaySeconds,Loop=Loop,RatePerSecond=RatePerSecond,
        Bursts=Bursts,MaxParticles=MaxParticles,Seed=Seed,LifetimeSeconds=LifetimeSeconds,Speed=Speed,
        InitialVelocity=InitialVelocity,StartSizeRange=StartSizeRange,
        UseSpeedRange=UseSpeedRange,UseLifetimeRange=UseLifetimeRange,VelocityDivergenceRadians=VelocityDivergenceRadians,
        RotationRadians=RotationRadians,AngularSpeedRadians=AngularSpeedRadians,StartSize=StartSize,StartColor=StartColor,
        SizeOverLife=new ParticleCurve(SizeOverLife),
        ColorOverLife=AlphaOverLife.Length==0 ? new ParticleGradient(ColorOverLife) : new ParticleGradient(ColorOverLife,AlphaOverLife),
        Gravity=Gravity,Force=Force,ForceFields=ForceFields,VelocityOverLife=VelocityOverLife,Drag=Drag,
        TurbulenceIntensity=TurbulenceIntensity,TurbulenceFrequency=TurbulenceFrequency,
        SubEmitterId=subEmitterId,SubEmitterCount=SubEmitterCount,SubEmitterTrigger=SubEmitterTrigger,
        SubEmitterTime=SubEmitterTime,CollisionPlane=CollisionPlane,CollisionBounce=CollisionBounce,
        SimulationPaused=paused,Space=Space,Shape=Shape,ShapeExtents=ShapeExtents,ConeAngleRadians=ConeAngleRadians,
        Alignment=Alignment,Output=Output,SoftParticleFadeDistance=SoftParticleFadeDistance,
        Texture=Texture,Blend=Blend,AtlasColumns=AtlasColumns,AtlasRows=AtlasRows
    };
}
