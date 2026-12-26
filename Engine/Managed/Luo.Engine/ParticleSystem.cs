using System.Numerics;

namespace Luo.Engine;

public enum ParticleSystemPlaybackState { Stopped=0, Playing=1, Paused=2, Draining=3 }
public readonly record struct SceneParticleLineSegment(Vector3 Start,Vector3 End);

public sealed class ParticleSystem
{
    private readonly ParticleSystemManager manager;
    private readonly ParticleSystemInstanceState state;
    private readonly ulong generation;
    internal ParticleSystem(ParticleSystemManager manager,ParticleSystemInstanceState state)
    { this.manager=manager; this.state=state; generation=state.Generation; }
    public string EffectName=>manager.GetAssetName(state,generation);
    public ParticleSystemPlaybackState State=>manager.GetState(state,generation);
    public bool IsAlive=>State is ParticleSystemPlaybackState.Playing or ParticleSystemPlaybackState.Paused or ParticleSystemPlaybackState.Draining;
    public Matrix4x4 Pose { get=>manager.GetPose(state,generation); set=>manager.SetPose(state,generation,value); }
    public void Play()=>manager.Play(state,generation);
    public void Stop(bool clear=false)=>manager.Stop(state,generation,clear);
    public void Pause()=>manager.Pause(state,generation);
    public void Resume()=>manager.Resume(state,generation);
    public void Restart()=>manager.Restart(state,generation);
    public bool SendEvent(string name)=>manager.SendEvent(state,generation,name);
    public void SetParameter(string name,float value)=>manager.SetParameter(state,generation,name,value);
    public void ClearInputs()=>manager.ClearInputs(state,generation);
    public void AddLineSegment(Vector3 start,Vector3 end)=>manager.AddLineSegment(state,generation,start,end);
    public void AddTrailPoint(Vector3 position)=>manager.AddTrailPoint(state,generation,position);
    public void AddImpact(Vector3 position)=>manager.AddImpact(state,generation,position);
}

internal sealed class ParticleEmitterRuntime
{
    public required ParticleEmitterAsset Asset;
    public required SceneParticleEmitterSettings Settings;
    public required uint EmitterId;
    public ParticleBurst[] Bursts=[];
    public double Clock,RateRemainder,CycleStart,CycleDuration;
    public long Cycle;
    public int BurstIndex;
    public uint PendingCount,Seed;
    public bool Completed;
}

internal sealed class ParticleSystemInstanceState
{
    public ulong Generation;
    public bool InUse;
    public ParticleEffectAsset Asset=null!;
    public ParticleSystemPlaybackState Playback;
    public ParticleSystemPlaybackState ResumeState;
    public Matrix4x4 Pose=Matrix4x4.Identity;
    public Vector3 Position;
    public Quaternion Rotation=Quaternion.Identity;
    public double DrainRemaining;
    public bool ClearOnStop;
    public ParticleEmitterRuntime[] Emitters=[];
    public readonly Dictionary<string,float> Parameters=new(StringComparer.OrdinalIgnoreCase);
    public readonly SceneParticleLineSegment[] LineSegments=new SceneParticleLineSegment[128];
    public readonly Vector3[] Impacts=new Vector3[128];
    public readonly Vector3[] TrailPoints=new Vector3[128];
    public readonly float[] TrailAges=new float[128];
    public int LineSegmentCount,ImpactCount,TrailHead,TrailCount;
}
