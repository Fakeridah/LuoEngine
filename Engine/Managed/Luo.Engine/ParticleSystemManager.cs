using System.Numerics;

namespace Luo.Engine;

public sealed class ParticleSystemManager : IDisposable
{
    private const int MaxEmitters=1024;
    private const int MaxSystems=64;
    private readonly SceneRenderPlan plan;
    private readonly Dictionary<string,ParticleEffectAsset> assets=new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ParticleSystemInstanceState> active=new(MaxSystems);
    private readonly Stack<ParticleSystemInstanceState> pooled=new(MaxSystems);
    private readonly Stack<uint> emitterIds=new(MaxEmitters);
    private readonly bool[] emitterIdsUsed=new bool[MaxEmitters];
    private readonly SceneParticleEmitterSettings?[] emitterSettings=new SceneParticleEmitterSettings?[MaxEmitters];
    private ulong revision;
    private bool disposed;

    public ParticleSystemManager(SceneRenderPlan plan)
    {
        this.plan=plan??throw new ArgumentNullException(nameof(plan));
        for(uint i=MaxEmitters;i>0;i--) emitterIds.Push(i-1);
        plan.GpuParticleDraws.Capacity=Math.Max(plan.GpuParticleDraws.Capacity,MaxEmitters*5);
    }
    public int ActiveCount=>active.Count;
    public int RegisteredAssetCount=>assets.Count;

    public void RegisterAsset(ParticleEffectAsset asset)
    {
        ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(asset); asset.Validate();
        if(assets.TryGetValue(asset.Name,out var old))
        {
            if(ReferenceEquals(old,asset)) return;
            if(active.Any(s=>ReferenceEquals(s.Asset,old)))
                throw new InvalidOperationException("Cannot replace a particle asset while instances are active: "+asset.Name);
        }
        assets[asset.Name]=asset;
    }

    public int RegisterAssetsFromDirectory(string directory)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if(!Directory.Exists(directory)) return 0;
        string[] paths=Directory.GetFiles(directory,"*.json",SearchOption.TopDirectoryOnly);
        Array.Sort(paths,StringComparer.OrdinalIgnoreCase);
        foreach(string path in paths) RegisterAsset(ParticleEffectAsset.Load(path));
        return paths.Length;
    }

    public ParticleSystem PlayEffect(string assetName,Matrix4x4 pose)
    {
        ThrowIfDisposed();
        if(!assets.TryGetValue(assetName,out var asset)) throw new KeyNotFoundException("Unknown particle effect: "+assetName);
        if(!Finite(pose) || !Matrix4x4.Decompose(pose,out _,out var rotation,out var position))
            throw new ArgumentException("Particle effect pose must be finite and decomposable.",nameof(pose));
        int sameAsset=0;
        foreach(var existing in active) if(ReferenceEquals(existing.Asset,asset)) sameAsset++;
        if(sameAsset>=asset.MaxInstances || active.Count>=MaxSystems || emitterIds.Count<asset.Emitters.Length)
            throw new InvalidOperationException("Particle effect instance capacity is exhausted: "+asset.Name);

        var state=pooled.Count>0 ? pooled.Pop() : new ParticleSystemInstanceState();
        Span<uint> allocated=stackalloc uint[32];
        int allocatedCount=0;
        for(int i=0;i<asset.Emitters.Length;i++) allocated[allocatedCount++]=emitterIds.Pop();
        try
        {
            if(state.Emitters.Length<asset.Emitters.Length)
                Array.Resize(ref state.Emitters,asset.Emitters.Length);
            state.EmitterCount=asset.Emitters.Length;
            for(int i=0;i<state.EmitterCount;i++)
            {
                var source=asset.Emitters[i];
                int childIndex=source.SubEmitter is { } name ? FindEmitterIndex(asset.Emitters,name) : -1;
                uint? child=childIndex>=0 ? allocated[childIndex] : null;
                var emitter=state.Emitters[i] ??= new ParticleEmitterRuntime();
                emitter.Asset=source; emitter.Settings=source.ToSettings(child); emitter.EmitterId=allocated[i];
                emitterIdsUsed[emitter.EmitterId]=true; emitterSettings[emitter.EmitterId]=emitter.Settings;
                emitter.Bursts=source.Bursts; emitter.Clock=emitter.RateRemainder=0;
                emitter.Seed=unchecked((uint)source.Seed); emitter.ParticleIndex=0;
                emitter.Cycle=0; emitter.BurstIndex=0; emitter.PendingCount=0; emitter.Completed=false;
                emitter.CycleStart=source.StartDelaySeconds;
                emitter.CycleDuration=SampleDuration(source,emitter.Seed);
            }
            state.Generation++; if(state.Generation==0) state.Generation++;
            state.InUse=true; state.Asset=asset; state.Playback=ParticleSystemPlaybackState.Playing;
            state.ResumeState=ParticleSystemPlaybackState.Playing; state.Pose=pose;
            state.Position=position; state.Rotation=Quaternion.Normalize(rotation);
            state.EffectTimeSeconds=0; state.DrainRemaining=0;
            state.DrainDuration=asset.MaximumCascadeLifetime+0.1;
            state.ClearOnStop=state.RestartAfterClear=state.RestartPaused=false;
            state.Parameters.Clear();
            foreach(var parameter in asset.Parameters) state.Parameters.Add(parameter.Name,parameter.Default);
            foreach(var parameter in asset.Parameters) ApplyParameter(state,parameter,parameter.Default);
            state.LineSegmentCount=state.LineMarkerCount=state.ImpactCount=0;
            var handle=new ParticleSystem(this,state);
            active.Add(state);
            return handle;
        }
        catch
        {
            for(int i=0;i<allocatedCount;i++) emitterIds.Push(allocated[i]);
            state.EmitterCount=0;
            state.InUse=false; pooled.Push(state); throw;
        }
    }

    public void FixedUpdate(float deltaTime,Quaternion cameraRotation)
    {
        ThrowIfDisposed();
        if(!float.IsFinite(deltaTime) || deltaTime<0 || !Finite(cameraRotation))
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if(active.Count==0) return;
        if(!plan.GpuParticleSteps.TryEnqueue(deltaTime,out var step))
            throw new InvalidOperationException("GPU particle fixed-step queue is full; render must consume queued steps.");
        Quaternion camera=Quaternion.Normalize(cameraRotation);
        Vector3 cameraRight=Vector3.Transform(Vector3.UnitX,camera),cameraUp=Vector3.Transform(Vector3.UnitY,camera);
        for(int systemIndex=active.Count-1;systemIndex>=0;systemIndex--)
        {
            var state=active[systemIndex];
            bool paused=state.Playback==ParticleSystemPlaybackState.Paused;
            bool emitting=state.Playback==ParticleSystemPlaybackState.Playing;
            if(!paused) state.EffectTimeSeconds+=deltaTime;
            if(!paused) AdvanceTrailHistory(state,deltaTime);
            bool allCompleted=true;
            for(int emitterIndex=0;emitterIndex<state.EmitterCount;emitterIndex++)
            {
                var emitter=state.Emitters[emitterIndex];
                var settings=emitter.Settings;
                emitterSettings[emitter.EmitterId]=settings;
                Matrix4x4 transform=settings.Space==SceneParticleSpace.Local
                    ? settings.EmitterTransform*Matrix4x4.CreateTranslation(settings.EmitterOffset)*state.Pose
                    : state.Pose;
                if(!step.TryAddDefinition(new SceneGpuParticleEmitterDefinition(emitter.EmitterId,++revision,
                    settings,transform,paused&&!state.ClearOnStop,state.ClearOnStop)))
                    throw new InvalidOperationException("GPU particle emitter-definition step limit exceeded.");
                if(emitting)
                {
                    uint count=AdvanceEmitter(emitter,deltaTime);
                    if(count>0)
                        AddRequest(step,state,emitter,count,state.Position,settings.StartSize.X,settings.StartSize.Y,
                            emitter.Asset.Input==ParticleEmitterInput.Rate ? settings.InitialVelocity : Vector3.Zero,0,deltaTime);
                    if(emitter.Asset.Input==ParticleEmitterInput.LineSegments)
                        EmitLines(step,state,emitter,cameraRight,cameraUp,deltaTime,false);
                    else if(emitter.Asset.Input==ParticleEmitterInput.LineEnds)
                        EmitLines(step,state,emitter,cameraRight,cameraUp,deltaTime,true);
                    else if(emitter.Asset.Input==ParticleEmitterInput.LineMarkers)
                        EmitLineMarkers(step,state,emitter,deltaTime);
                    else if(emitter.Asset.Input==ParticleEmitterInput.Impacts)
                        EmitImpacts(step,state,emitter,deltaTime);
                    else if(emitter.Asset.Input==ParticleEmitterInput.Trail)
                        EmitTrail(step,state,emitter,cameraRight,cameraUp,deltaTime);
                }
                else if(state.Playback==ParticleSystemPlaybackState.Draining && !state.ClearOnStop &&
                    emitter.Asset.Input==ParticleEmitterInput.Trail)
                    EmitTrail(step,state,emitter,cameraRight,cameraUp,deltaTime);
                allCompleted &= emitter.Completed;
            }
            state.LineSegmentCount=state.LineMarkerCount=state.ImpactCount=0;
            if(state.ClearOnStop)
            {
                if(state.RestartAfterClear)
                {
                    state.ClearOnStop=false; state.RestartAfterClear=false;
                    state.Playback=state.RestartPaused ? ParticleSystemPlaybackState.Paused : ParticleSystemPlaybackState.Playing;
                    state.ResumeState=ParticleSystemPlaybackState.Playing; state.RestartPaused=false;
                    state.EffectTimeSeconds=0; state.DrainRemaining=0;
                }
                else Recycle(state,systemIndex);
                continue;
            }
            if(emitting && allCompleted)
            {
                state.Playback=ParticleSystemPlaybackState.Draining;
                state.DrainRemaining=state.DrainDuration;
            }
            else if(state.Playback==ParticleSystemPlaybackState.Draining)
            {
                state.DrainRemaining-=deltaTime;
                if(state.DrainRemaining<=0) Recycle(state,systemIndex);
            }
        }
    }

    public void Update()
    {
        ThrowIfDisposed(); plan.GpuParticleDraws.Clear();
        foreach(var state in active)
        {
            if(state.ClearOnStop) continue;
            for(int emitterIndex=0;emitterIndex<state.EmitterCount;emitterIndex++)
            {
                var emitter=state.Emitters[emitterIndex];
                Vector3 sortPosition=Vector3.Transform(emitter.Settings.EmitterOffset,state.Pose);
                plan.GpuParticleDraws.Add(new SceneGpuParticleDraw(emitter.EmitterId,emitter.Asset.Texture,
                    emitter.Settings.Blend,sortPosition,emitter.Settings.Output,emitter.Settings.MeshPrimitive,
                    emitter.Asset.NoiseTexture,emitter.Asset.NormalTexture,emitter.Settings.LineTargetOffset,
                    emitter.Settings.AlphaClipThreshold,(float)state.EffectTimeSeconds,
                    emitter.Asset.BakedAlphaAnimation?.DurationSeconds??0,
                    emitter.Asset.AlphaAnimationPeriodSeconds??0,
                    ParticleAnimationFlags(emitter.Asset.RandomizeAlphaAnimationPhase,
                        emitter.Asset.BakedAlphaAnimation?.Step??false),
                    emitter.Asset.BakedAlphaAnimation?.Samples,emitter.Asset.OutputColor??Vector3.One,
                    emitter.Asset.LitOutput,emitter.Settings.PlanarPrimitive,emitter.Settings.PlanarCropFactor,
                    emitter.Asset.NormalBendingFactor,emitter.Asset.ReceiveShadows,1,emitter.Asset.SubpixelAA,
                    emitter.Settings.LineScaleWithParticleSize,emitter.Settings.LineCentered,emitter.Asset.Sorting));
                foreach(var output in emitter.Asset.AdditionalOutputs)
                    plan.GpuParticleDraws.Add(new SceneGpuParticleDraw(emitter.EmitterId,
                        output.Texture??emitter.Asset.Texture,output.Blend??emitter.Settings.Blend,sortPosition,
                        output.Output??emitter.Settings.Output,output.MeshPrimitive??emitter.Settings.MeshPrimitive,
                        output.NoiseTexture??emitter.Asset.NoiseTexture,
                        output.NormalTexture??emitter.Asset.NormalTexture,
                        output.LineTargetOffset??emitter.Settings.LineTargetOffset,
                        output.AlphaClipThreshold??emitter.Settings.AlphaClipThreshold,(float)state.EffectTimeSeconds,
                        output.BakedAlphaAnimation?.DurationSeconds??emitter.Asset.BakedAlphaAnimation?.DurationSeconds??0,
                        output.AlphaAnimationPeriodSeconds??emitter.Asset.AlphaAnimationPeriodSeconds??0,
                        ParticleAnimationFlags(output.RandomizeAlphaAnimationPhase??emitter.Asset.RandomizeAlphaAnimationPhase,
                            output.BakedAlphaAnimation?.Step??emitter.Asset.BakedAlphaAnimation?.Step??false),
                        output.BakedAlphaAnimation?.Samples??emitter.Asset.BakedAlphaAnimation?.Samples,
                        output.OutputColor??emitter.Asset.OutputColor??Vector3.One,
                        output.LitOutput??emitter.Asset.LitOutput,
                        output.PlanarPrimitive??emitter.Settings.PlanarPrimitive,
                        output.PlanarCropFactor??emitter.Settings.PlanarCropFactor,
                        output.NormalBendingFactor??emitter.Asset.NormalBendingFactor,
                        output.ReceiveShadows??emitter.Asset.ReceiveShadows,output.SizeScale??1,
                        output.SubpixelAA??emitter.Asset.SubpixelAA,
                        output.LineScaleWithParticleSize??emitter.Settings.LineScaleWithParticleSize,
                        output.LineCentered??emitter.Settings.LineCentered,
                        output.Sorting??emitter.Asset.Sorting));
            }
        }
    }

    private static uint ParticleAnimationFlags(bool randomizePhase,bool stepCurve)=>(randomizePhase ? 1u : 0u)|(stepCurve ? 2u : 0u);

    internal string GetAssetName(ParticleSystemInstanceState state,ulong generation)=>Get(state,generation).Asset.Name;
    internal ParticleSystemPlaybackState GetState(ParticleSystemInstanceState state,ulong generation)=>Get(state,generation).Playback;
    internal Matrix4x4 GetPose(ParticleSystemInstanceState state,ulong generation)=>Get(state,generation).Pose;
    internal void SetPose(ParticleSystemInstanceState state,ulong generation,Matrix4x4 pose)
    {
        var current=Get(state,generation);
        if(!Finite(pose) || !Matrix4x4.Decompose(pose,out _,out var rotation,out var position))
            throw new ArgumentException("Particle effect pose must be finite and decomposable.",nameof(pose));
        current.Pose=pose; current.Position=position; current.Rotation=Quaternion.Normalize(rotation);
    }
    internal void Play(ParticleSystemInstanceState state,ulong generation)
    {
        var current=Get(state,generation);
        if(current.Playback==ParticleSystemPlaybackState.Stopped) Restart(state,generation);
        else if(current.Playback==ParticleSystemPlaybackState.Paused) Resume(state,generation);
    }
    internal void Stop(ParticleSystemInstanceState state,ulong generation,bool clear)
    {
        var current=Get(state,generation);
        if(current.Playback==ParticleSystemPlaybackState.Stopped) return;
        clear|=current.ClearOnStop;
        if(clear)
        {
            current.Playback=ParticleSystemPlaybackState.Draining;
            current.ResumeState=ParticleSystemPlaybackState.Draining;
            current.RestartAfterClear=false; current.RestartPaused=false;
        }
        else if(current.Playback==ParticleSystemPlaybackState.Paused) current.ResumeState=ParticleSystemPlaybackState.Draining;
        else current.Playback=ParticleSystemPlaybackState.Draining;
        current.ClearOnStop=clear;
        current.LineSegmentCount=current.LineMarkerCount=current.ImpactCount=0;
        if(clear) current.TrailHead=current.TrailCount=0;
        current.DrainRemaining=Math.Max(current.DrainRemaining,current.DrainDuration);
    }
    internal void Pause(ParticleSystemInstanceState state,ulong generation)
    {
        var current=Get(state,generation);
        if(current.Playback is not (ParticleSystemPlaybackState.Playing or ParticleSystemPlaybackState.Draining)) return;
        if(current.RestartAfterClear) { current.RestartPaused=true; return; }
        current.ResumeState=current.Playback; current.Playback=ParticleSystemPlaybackState.Paused;
    }
    internal void Resume(ParticleSystemInstanceState state,ulong generation)
    {
        var current=Get(state,generation);
        if(current.RestartAfterClear) { current.RestartPaused=false; return; }
        if(current.Playback==ParticleSystemPlaybackState.Paused) current.Playback=current.ResumeState;
    }
    internal void Restart(ParticleSystemInstanceState state,ulong generation)
    {
        var current=Get(state,generation);
        for(int emitterIndex=0;emitterIndex<current.EmitterCount;emitterIndex++)
        {
            var emitter=current.Emitters[emitterIndex];
            emitter.Clock=emitter.RateRemainder=0; emitter.Cycle=0; emitter.BurstIndex=0;
            emitter.PendingCount=0; emitter.ParticleIndex=0; emitter.Completed=false; emitter.Seed=unchecked((uint)emitter.Asset.Seed);
            emitter.CycleStart=emitter.Asset.StartDelaySeconds;
            emitter.CycleDuration=SampleDuration(emitter.Asset,emitter.Seed);
        }
        current.Playback=ParticleSystemPlaybackState.Draining; current.ResumeState=ParticleSystemPlaybackState.Playing;
        current.EffectTimeSeconds=0;
        current.DrainRemaining=0; current.ClearOnStop=true; current.RestartAfterClear=true; current.RestartPaused=false;
        current.LineSegmentCount=current.LineMarkerCount=current.ImpactCount=0;
        current.TrailHead=current.TrailCount=0;
    }
    internal bool SendEvent(ParticleSystemInstanceState state,ulong generation,string name)
    {
        var current=Get(state,generation);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        foreach(var evt in current.Asset.Events)
        {
            if(!string.Equals(evt.Name,name,StringComparison.OrdinalIgnoreCase)) continue;
            switch(evt.Action)
            {
                case ParticleEffectEventAction.EmitBurst:
                    var emitter=FindEmitter(current,evt.Emitter!);
                    emitter.PendingCount=SaturatingAdd(emitter.PendingCount,evt.Count);
                    break;
                case ParticleEffectEventAction.Play: Play(state,generation); break;
                case ParticleEffectEventAction.Stop: Stop(state,generation,false); break;
                case ParticleEffectEventAction.Pause: Pause(state,generation); break;
                case ParticleEffectEventAction.Resume: Resume(state,generation); break;
                case ParticleEffectEventAction.Restart: Restart(state,generation); break;
                default: throw new InvalidDataException("Unsupported particle effect event.");
            }
            return true;
        }
        return false;
    }
    internal void SetParameter(ParticleSystemInstanceState state,ulong generation,string name,float value)
    {
        var current=Get(state,generation);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if(!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        foreach(var parameter in current.Asset.Parameters)
        {
            if(!string.Equals(parameter.Name,name,StringComparison.OrdinalIgnoreCase)) continue;
            if(value<parameter.Min || value>parameter.Max) throw new ArgumentOutOfRangeException(nameof(value));
            var emitter=FindEmitter(current,parameter.Emitter);
            switch(parameter.Target)
            {
                case ParticleParameterTarget.SpeedMin when value>emitter.Settings.Speed.Max:
                case ParticleParameterTarget.SpeedMax when value<emitter.Settings.Speed.Min:
                    throw new ArgumentOutOfRangeException(nameof(value),"Particle speed range would be inverted.");
                case ParticleParameterTarget.SizeX when value<=0:
                case ParticleParameterTarget.SizeY when value<=0:
                    throw new ArgumentOutOfRangeException(nameof(value),"Particle dimensions must remain positive.");
                case ParticleParameterTarget.ColorA when value<0 || value>1:
                    throw new ArgumentOutOfRangeException(nameof(value),"Particle alpha must stay in [0,1].");
                case ParticleParameterTarget.RatePerSecond when value<0 || value>100000:
                    throw new ArgumentOutOfRangeException(nameof(value),"Particle rate is outside the supported range.");
            }
            current.Parameters[parameter.Name]=value;
            ApplyParameter(current,parameter,value); return;
        }
        throw new KeyNotFoundException("Unknown particle parameter: "+name);
    }
    internal void SetEmitterRate(ParticleSystemInstanceState state,ulong generation,string name,float ratePerSecond)
    {
        var current=Get(state,generation);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if(!float.IsFinite(ratePerSecond) || ratePerSecond<0) throw new ArgumentOutOfRangeException(nameof(ratePerSecond));
        var emitter=FindEmitter(current,name);
        if(emitter.Asset.Input!=ParticleEmitterInput.Rate)
            throw new InvalidOperationException("Only rate-input emitters have a configurable emission rate.");
        emitter.Settings=emitter.Settings with { RatePerSecond=ratePerSecond };
    }
    internal void ClearInputs(ParticleSystemInstanceState state,ulong generation)
    { var current=Get(state,generation); current.LineSegmentCount=current.LineMarkerCount=current.ImpactCount=0; current.TrailHead=current.TrailCount=0; }
    internal void AddLineSegment(ParticleSystemInstanceState state,ulong generation,Vector3 start,Vector3 end)
    {
        var current=Get(state,generation);
        if(!Finite(start) || !Finite(end) || current.LineSegmentCount==current.LineSegments.Length)
            throw new ArgumentOutOfRangeException(nameof(end));
        current.LineSegments[current.LineSegmentCount++]=new SceneParticleLineSegment(start,end);
    }
    internal void AddLineMarker(ParticleSystemInstanceState state,ulong generation,Vector3 position)
    {
        var current=Get(state,generation);
        if(!Finite(position) || current.LineMarkerCount==current.LineMarkers.Length)
            throw new ArgumentOutOfRangeException(nameof(position));
        current.LineMarkers[current.LineMarkerCount++]=position;
    }
    internal void AddImpact(ParticleSystemInstanceState state,ulong generation,Vector3 position)
    {
        var current=Get(state,generation);
        if(!Finite(position) || current.ImpactCount==current.Impacts.Length)
            throw new ArgumentOutOfRangeException(nameof(position));
        current.Impacts[current.ImpactCount++]=position;
    }
    internal void AddTrailPoint(ParticleSystemInstanceState state,ulong generation,Vector3 position)
    {
        var current=Get(state,generation);
        if(!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        if(current.TrailCount==current.TrailPoints.Length)
        { current.TrailHead=(current.TrailHead+1)%current.TrailPoints.Length; current.TrailCount--; }
        int index=(current.TrailHead+current.TrailCount)%current.TrailPoints.Length;
        current.TrailPoints[index]=position; current.TrailAges[index]=0; current.TrailCount++;
    }

    private static uint AdvanceEmitter(ParticleEmitterRuntime emitter,float dt)
    {
        uint count=emitter.PendingCount; emitter.PendingCount=0;
        if(emitter.Asset.Input!=ParticleEmitterInput.Rate)
        {
            if(!emitter.Settings.Loop && !emitter.Completed)
            {
                emitter.Clock+=dt;
                if(emitter.Clock>=emitter.CycleStart+emitter.CycleDuration)
                    emitter.Completed=true;
            }
            return count;
        }
        if(emitter.Completed) return count;
        double start=emitter.Clock,end=start+dt;
        if(!double.IsFinite(end)) throw new ArgumentOutOfRangeException(nameof(dt));
        int loops=0;
        while(start<end-1e-12)
        {
            if(start<emitter.Settings.StartDelaySeconds)
            { start=Math.Min(end,emitter.Settings.StartDelaySeconds); continue; }
            double duration=emitter.CycleDuration;
            double cycleStart=emitter.CycleStart;
            if(!emitter.Settings.Loop && start>=cycleStart+duration)
            { emitter.Completed=true; break; }
            double cycleEnd=cycleStart+duration, segmentEnd=Math.Min(end,cycleEnd);
            double localStart=Math.Max(0,start-cycleStart),localEnd=segmentEnd-cycleStart;
            while(emitter.BurstIndex<emitter.Bursts.Length && emitter.Bursts[emitter.BurstIndex].TimeSeconds<=localEnd+1e-9)
            {
                var burst=emitter.Bursts[emitter.BurstIndex++];
                if(burst.TimeSeconds+1e-9>=localStart)
                    count=SaturatingAdd(count,SampleBurstCount(burst,emitter.Seed++));
            }
            double activeSeconds=Math.Max(0,segmentEnd-start);
            double exact=emitter.RateRemainder+activeSeconds*emitter.Settings.RatePerSecond;
            uint rateCount=exact>=uint.MaxValue ? uint.MaxValue : (uint)Math.Floor(exact);
            emitter.RateRemainder=exact-rateCount; count=SaturatingAdd(count,rateCount);
            start=segmentEnd;
            if(segmentEnd>=cycleEnd-1e-9)
            {
                if(!emitter.Settings.Loop) { emitter.Completed=true; break; }
                emitter.Cycle++; emitter.CycleStart=cycleEnd; emitter.BurstIndex=0;
                emitter.CycleDuration=SampleDuration(emitter.Asset,emitter.Seed++);
                if(++loops>1024) throw new ArgumentOutOfRangeException(nameof(dt),"Particle loop interval is too large.");
            }
        }
        emitter.Clock=end; return count;
    }

    private void EmitLines(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,Vector3 cameraRight,Vector3 cameraUp,float dt,bool endsOnly)
    {
        if(endsOnly)
        {
            for(int i=0;i<state.LineSegmentCount;i++)
                AddRequest(step,state,emitter,1,state.LineSegments[i].End,emitter.Asset.LineMarkerSize,
                    emitter.Asset.LineMarkerSize,Vector3.Zero,0,dt);
            return;
        }
        int subdivisions=emitter.Asset.LineSubdivisions;
        for(int i=0;i<state.LineSegmentCount;i++)
            EmitRibbonSegment(step,state,emitter,state.LineSegments[i],cameraRight,cameraUp,dt,
                emitter.Asset.LineWidth,subdivisions);
    }
    private void EmitTrail(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,Vector3 cameraRight,Vector3 cameraUp,float dt)
    {
        for(int i=1;i<state.TrailCount;i++)
        {
            int a=(state.TrailHead+i-1)%state.TrailPoints.Length,b=(state.TrailHead+i)%state.TrailPoints.Length;
            if(state.TrailAges[a]>emitter.Asset.TrailLifetimeSeconds || state.TrailAges[b]>emitter.Asset.TrailLifetimeSeconds) continue;
            float normalizedAge=Math.Clamp((state.TrailAges[a]+state.TrailAges[b])/(2*emitter.Asset.TrailLifetimeSeconds),0,1);
            float width=emitter.Asset.TrailWidth*emitter.Settings.SizeOverLife.Evaluate(normalizedAge);
            EmitRibbonSegment(step,state,emitter,new(state.TrailPoints[a],state.TrailPoints[b]),
                cameraRight,cameraUp,dt,width,emitter.Asset.LineSubdivisions);
        }
    }
    private void EmitRibbonSegment(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,SceneParticleLineSegment segment,Vector3 cameraRight,Vector3 cameraUp,
        float dt,float width,int subdivisions)
    {
        Vector3 delta=segment.End-segment.Start;
        if(delta.LengthSquared()<1e-8f) return;
        for(int sub=0;sub<subdivisions;sub++)
        {
            if(step.RequestCount==SceneGpuParticleStep.MaxRequests) return;
            Vector3 a=Vector3.Lerp(segment.Start,segment.End,(float)sub/subdivisions);
            Vector3 b=Vector3.Lerp(segment.Start,segment.End,(float)(sub+1)/subdivisions);
            Vector3 d=b-a; float x=Vector3.Dot(d,cameraRight),y=Vector3.Dot(d,cameraUp);
            float projectedLength=MathF.Sqrt(x*x+y*y);
            if(projectedLength<1e-4f) continue;
            AddRequest(step,state,emitter,1,(a+b)*.5f,width,projectedLength,
                Vector3.Zero,MathF.Atan2(-x,y),dt);
        }
    }
    private static void AdvanceTrailHistory(ParticleSystemInstanceState state,float dt)
    {
        float lifetime=0;
        for(int i=0;i<state.EmitterCount;i++)
        {
            var emitter=state.Emitters[i];
            if(emitter.Asset.Input==ParticleEmitterInput.Trail) lifetime=MathF.Max(lifetime,emitter.Asset.TrailLifetimeSeconds);
        }
        for(int i=0;i<state.TrailCount;i++)
        {
            int index=(state.TrailHead+i)%state.TrailPoints.Length;
            state.TrailAges[index]+=dt;
        }
        while(state.TrailCount>0 && (lifetime<=0 || state.TrailAges[state.TrailHead]>lifetime))
        { state.TrailHead=(state.TrailHead+1)%state.TrailPoints.Length; state.TrailCount--; }
    }
    private void EmitImpacts(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,float dt)
    {
        uint count=emitter.Asset.InputCount;
        for(int i=0;i<state.ImpactCount;i++)
            AddRequest(step,state,emitter,count,state.Impacts[i],emitter.Settings.StartSize.X,
                emitter.Settings.StartSize.Y,Vector3.UnitZ,0,dt);
    }
    private void EmitLineMarkers(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,float dt)
    {
        for(int i=0;i<state.LineMarkerCount;i++)
            AddRequest(step,state,emitter,1,state.LineMarkers[i],emitter.Settings.StartSize.X,
                emitter.Settings.StartSize.Y,Vector3.Zero,0,dt);
    }
    private void AddRequest(SceneGpuParticleStep step,ParticleSystemInstanceState state,
        ParticleEmitterRuntime emitter,uint count,Vector3 position,float size,float sizeY,Vector3 velocity,
        float rotation,float dt)
    {
        var settings=emitter.Settings;
        count=Math.Min(count,(uint)settings.MaxParticles);
        if(count==0) return;
        if(!Matrix4x4.Decompose(settings.EmitterTransform,out _,out var emitterRotation,out _))
            throw new InvalidOperationException("Particle emitter transform must be decomposable.");
        Quaternion shapeRotation=settings.Space==SceneParticleSpace.Local ? Quaternion.Identity :
            Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateFromQuaternion(emitterRotation)*
                Matrix4x4.CreateFromQuaternion(state.Rotation));
        Vector3 worldEmitterOffset=Vector3.Transform(settings.EmitterOffset,state.Pose)-state.Position;
        Vector3 requestPosition=settings.Space==SceneParticleSpace.Local ? Vector3.Zero : position+worldEmitterOffset;
        Vector3 requestVelocity=velocity==Vector3.Zero
            ? Vector3.Zero
            : settings.Space==SceneParticleSpace.Local ? velocity : Vector3.Transform(velocity,state.Rotation);
        if(emitter.Asset.Input is ParticleEmitterInput.LineSegments or ParticleEmitterInput.LineEnds)
            shapeRotation=Quaternion.Identity;
        float lifetime=settings.UseLifetimeRange ? settings.LifetimeSeconds.Min : MathF.Max(dt,1e-4f);
        uint indexOffset=emitter.ParticleIndex;
        if(!step.TryAddRequest(new SceneGpuParticleEmitRequest(requestPosition,size,requestVelocity,
            MathF.Max(lifetime,1e-4f),settings.StartColor,count,emitter.EmitterId,sizeY,emitter.Seed++,
            rotation,0,indexOffset,shapeRotation)))
            throw new InvalidOperationException("GPU particle emit-request step limit exceeded.");
        emitter.ParticleIndex=uint.MaxValue-emitter.ParticleIndex<count ? uint.MaxValue : emitter.ParticleIndex+count;
    }

    private static float SampleRange(ParticleRange range,uint seed)
    {
        uint x=HashSeed(seed);
        float t=(x&0x00ffffffu)*(1f/16777216f);
        return range.Min+(range.Max-range.Min)*t;
    }
    private static uint SampleBurstCount(ParticleBurst burst,uint seed)
    {
        if(burst.MaxCount<=0) return (uint)burst.Count;
        uint min=(uint)burst.MinCount,span=(uint)(burst.MaxCount-burst.MinCount)+1;
        return min+HashSeed(seed)%span;
    }
    private static float SampleDuration(ParticleEmitterAsset asset,uint seed)=>
        asset.DurationRangeSeconds.Max>0 ? SampleRange(asset.DurationRangeSeconds,seed) : asset.DurationSeconds;
    private static uint HashSeed(uint x)
    { x^=x>>16; x*=0x7feb352du; x^=x>>15; x*=0x846ca68bu; x^=x>>16; return x; }
    private static uint SaturatingAdd(uint a,uint b)=>uint.MaxValue-a<b?uint.MaxValue:a+b;

    private static void ApplyParameter(ParticleSystemInstanceState state,ParticleParameterAsset parameter,float value)
    {
        for(int emitterIndex=0;emitterIndex<state.EmitterCount;emitterIndex++)
        {
            var emitter=state.Emitters[emitterIndex];
            if(!string.Equals(emitter.Asset.Name,parameter.Emitter,StringComparison.OrdinalIgnoreCase)) continue;
            var s=emitter.Settings;
            switch(parameter.Target)
            {
                case ParticleParameterTarget.RatePerSecond: emitter.Settings=s with { RatePerSecond=value }; break;
                case ParticleParameterTarget.SpeedMin: emitter.Settings=s with { Speed=new(value,s.Speed.Max) }; break;
                case ParticleParameterTarget.SpeedMax: emitter.Settings=s with { Speed=new(s.Speed.Min,value) }; break;
                case ParticleParameterTarget.SizeX: emitter.Settings=s with { StartSize=new(value,s.StartSize.Y) }; break;
                case ParticleParameterTarget.SizeY: emitter.Settings=s with { StartSize=new(s.StartSize.X,value) }; break;
                case ParticleParameterTarget.ColorR: emitter.Settings=s with { StartColor=new(value,s.StartColor.Y,s.StartColor.Z,s.StartColor.W) }; break;
                case ParticleParameterTarget.ColorG: emitter.Settings=s with { StartColor=new(s.StartColor.X,value,s.StartColor.Z,s.StartColor.W) }; break;
                case ParticleParameterTarget.ColorB: emitter.Settings=s with { StartColor=new(s.StartColor.X,s.StartColor.Y,value,s.StartColor.W) }; break;
                case ParticleParameterTarget.ColorA: emitter.Settings=s with { StartColor=new(s.StartColor.X,s.StartColor.Y,s.StartColor.Z,value) }; break;
                case ParticleParameterTarget.GravityX: emitter.Settings=s with { Gravity=new(value,s.Gravity.Y,s.Gravity.Z) }; break;
                case ParticleParameterTarget.GravityY: emitter.Settings=s with { Gravity=new(s.Gravity.X,value,s.Gravity.Z) }; break;
                case ParticleParameterTarget.GravityZ: emitter.Settings=s with { Gravity=new(s.Gravity.X,s.Gravity.Y,value) }; break;
                default: throw new InvalidDataException("Unsupported particle parameter target.");
            }
            return;
        }
    }

    private static ParticleEmitterRuntime FindEmitter(ParticleSystemInstanceState state,string name)
    {
        for(int i=0;i<state.EmitterCount;i++)
        {
            var emitter=state.Emitters[i];
            if(string.Equals(emitter.Asset.Name,name,StringComparison.OrdinalIgnoreCase)) return emitter;
        }
        throw new KeyNotFoundException("Unknown particle emitter: "+name);
    }
    private static int FindEmitterIndex(ParticleEmitterAsset[] emitters,string name)
    {
        for(int i=0;i<emitters.Length;i++)
            if(string.Equals(emitters[i].Name,name,StringComparison.OrdinalIgnoreCase)) return i;
        throw new KeyNotFoundException("Unknown child particle emitter: "+name);
    }
    private void Recycle(ParticleSystemInstanceState state,int index)
    {
        for(int i=0;i<state.EmitterCount;i++) emitterIds.Push(state.Emitters[i].EmitterId);
        active.RemoveAt(index); state.EmitterCount=0; state.Parameters.Clear(); state.InUse=false;
        state.Generation++; state.Playback=ParticleSystemPlaybackState.Stopped;
        state.ClearOnStop=state.RestartAfterClear=state.RestartPaused=false;
        state.LineSegmentCount=state.LineMarkerCount=state.ImpactCount=state.TrailHead=state.TrailCount=0; pooled.Push(state);
    }
    private ParticleSystemInstanceState Get(ParticleSystemInstanceState state,ulong generation)
    {
        ThrowIfDisposed();
        if(!state.InUse || state.Generation!=generation) throw new ObjectDisposedException(nameof(ParticleSystem));
        return state;
    }
    private static bool Finite(float x)=>float.IsFinite(x);
    private static bool Finite(Vector3 v)=>Finite(v.X)&&Finite(v.Y)&&Finite(v.Z);
    private static bool Finite(Quaternion q)=>Finite(q.X)&&Finite(q.Y)&&Finite(q.Z)&&Finite(q.W)&&
        MathF.Abs(q.LengthSquared()-1)<.01f;
    private static bool Finite(Matrix4x4 m)=>Finite(m.M11)&&Finite(m.M12)&&Finite(m.M13)&&Finite(m.M14)&&
        Finite(m.M21)&&Finite(m.M22)&&Finite(m.M23)&&Finite(m.M24)&&Finite(m.M31)&&Finite(m.M32)&&Finite(m.M33)&&
        Finite(m.M34)&&Finite(m.M41)&&Finite(m.M42)&&Finite(m.M43)&&Finite(m.M44);
    private void ThrowIfDisposed() { if(disposed) throw new ObjectDisposedException(nameof(ParticleSystemManager)); }
    public void Dispose()
    {
        if(disposed) return;
        // IDs can have left the active list while their GPU clear step is still queued.
        // Clear every ID this manager has used before another manager reuses the range.
        bool hasUsedEmitter=false;
        for(int i=0;i<emitterIdsUsed.Length;i++) hasUsedEmitter|=emitterIdsUsed[i];
        if(hasUsedEmitter)
        {
            if(!plan.GpuParticleSteps.TryEnqueue(0,out var clearStep))
            {
                plan.GpuParticleSteps.Clear();
                if(!plan.GpuParticleSteps.TryEnqueue(0,out clearStep))
                    throw new InvalidOperationException("GPU particle clear step could not be queued during dispose.");
            }
            for(uint emitterId=0;emitterId<MaxEmitters;emitterId++)
            {
                if(!emitterIdsUsed[emitterId]) continue;
                var settings=emitterSettings[emitterId]
                    ?? throw new InvalidOperationException("GPU particle emitter settings are missing during dispose.");
                if(!clearStep.TryAddDefinition(new SceneGpuParticleEmitterDefinition(emitterId,
                    ++revision,settings,Matrix4x4.Identity,false,true)))
                    throw new InvalidOperationException("GPU particle clear step exceeded emitter capacity.");
            }
        }
        active.Clear(); pooled.Clear(); assets.Clear(); plan.GpuParticleDraws.Clear(); disposed=true;
    }
}
