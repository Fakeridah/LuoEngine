using System.Numerics;
using Luo.Engine;

static class Program
{
    static int passed,failed;
    static Matrix4x4 Identity => Matrix4x4.Identity;
    static void Check(bool test,string message) { if(!test) throw new Exception(message); }
    static void Near(Vector3 a,Vector3 b,float epsilon=1e-4f) => Check(Vector3.Distance(a,b)<epsilon,$"{a} != {b}");
    static void Test(string name,Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS "+name); }
        catch(Exception e) { failed++; Console.WriteLine("FAIL "+name+" "+e.Message); }
    }
    static void Throws<T>(Action action) where T:Exception
    {
        try { action(); } catch(T) { return; }
        throw new Exception("Expected "+typeof(T).Name);
    }
    static void Main()
    {
        Test("nonlooping bursts and rate",()=>{
            var e=new SceneParticleEmitter(new() { DurationSeconds=2,Loop=false,RatePerSecond=2,
                Bursts=[new(0,2),new(.75f,1)],LifetimeSeconds=new(10,10),Speed=new(0,0) });
            e.Advance(2.1,Identity);
            Check(e.Count==7 && !e.IsEmitting && e.IsAlive,"Expected seven live particles");
            e.Advance(10,Identity);Check(!e.IsAlive,"Particles should expire");
        });
        Test("loop boundary bursts",()=>{
            var e=new SceneParticleEmitter(new() { DurationSeconds=1,RatePerSecond=0,
                Bursts=[new(0,2),new(.5f,1)],LifetimeSeconds=new(10,10) });
            e.Advance(2.1,Identity);Check(e.Count==8,"Loop event count");
            e.Stop();e.Advance(10,Identity);Check(!e.IsAlive,"Stop drains particles");
        });
        Test("frame subdivision and gravity",()=>{
            var s=new SceneParticleEmitterSettings { DurationSeconds=1,RatePerSecond=7,Seed=82,
                Bursts=[new(0,2),new(.4f,2)],LifetimeSeconds=new(1.2f,2.5f),Speed=new(1,3),
                Shape=SceneParticleShape.Sphere,ShapeExtents=new(2,1,3),Gravity=new(0,-9,0),
                RotationRadians=new(-1,1),AngularSpeedRadians=new(-2,2) };
            var a=new SceneParticleEmitter(s);var b=new SceneParticleEmitter(s);
            a.Advance(1.75,Identity);for(int i=0;i<105;i++) b.Advance(1.0/60,Identity);
            var x=a.BuildBatch(Identity).Particles;var y=b.BuildBatch(Identity).Particles;
            Check(x.Count==y.Count,"Count differs");
            for(int i=0;i<x.Count;i++) { Near(x[i].Position,y[i].Position);Check(Math.Abs(x[i].RotationRadians-y[i].RotationRadians)<1e-4,"Rotation differs"); }
            a.Restart();a.Advance(1.75,Identity);var z=a.BuildBatch(Identity).Particles;
            Check(z.Count==x.Count,"Restart count");for(int i=0;i<x.Count;i++) Near(x[i].Position,z[i].Position);
        });
        Test("local and world space",()=>{
            var s=new SceneParticleEmitterSettings { RatePerSecond=0,Bursts=[new(0,1)],Speed=new(0,0) };
            var world=new SceneParticleEmitter(s);var local=new SceneParticleEmitter(s with {Space=SceneParticleSpace.Local});
            var at10=Matrix4x4.CreateTranslation(10,0,0);var at20=Matrix4x4.CreateTranslation(20,0,0);
            world.Advance(0,at10);local.Advance(0,at10);
            Near(world.BuildBatch(at20).Particles[0].Position,new(10,0,0));
            Near(local.BuildBatch(at20).Particles[0].Position,new(20,0,0));
        });
        Test("moving emitter interpolation",()=>{
            var e=new SceneParticleEmitter(new() { RatePerSecond=2,LifetimeSeconds=new(10,10),Speed=new(0,0) });
            e.Advance(1,Identity,Matrix4x4.CreateTranslation(10,0,0));
            var p=e.BuildBatch(Matrix4x4.Identity).Particles;
            Check(p.Count==2,"Birth count");Near(p[0].Position,new(5,0,0));Near(p[1].Position,new(10,0,0));
        });
        Test("lifetime curves and atlas",()=>{
            var e=new SceneParticleEmitter(new() { RatePerSecond=0,Bursts=[new(0,1)],LifetimeSeconds=new(2,2),
                Speed=new(2,2),Gravity=new(0,-2,0),StartSize=new(2,4),
                SizeOverLife=new(new(0,1),new(1,0)),
                ColorOverLife=new(new(0,Vector4.One),new(1,new(1,0,0,0))),
                AtlasColumns=2,AtlasRows=2,Texture="effect.png",Blend=SceneParticleBlend.Additive });
            e.Advance(1,Identity);var batch=e.BuildBatch(Identity);var p=batch.Particles.Single();
            Near(p.Position,new(0,-1,2));Check(p.Size==new Vector2(1,2),"Size curve");
            Check(p.Color==new Vector4(1,.5f,.5f,.5f),"Color gradient");
            Check(p.Uv==new Vector4(0,.5f,.5f,.5f),"Atlas cell");
            Check(batch.Texture=="effect.png" && batch.Blend==SceneParticleBlend.Additive,"Batch metadata");
        });
        Test("capacity and stop",()=>{
            var e=new SceneParticleEmitter(new() { RatePerSecond=100,MaxParticles=3,LifetimeSeconds=new(1,1) });
            e.Advance(.5,Identity);Check(e.Count==3,"Capacity");
            e.Stop(true);Check(e.Count==0 && !e.IsAlive,"Clear");
            e.Restart();Check(e.IsEmitting,"Restart");
        });
        Test("delay and invalid input",()=>{
            var e=new SceneParticleEmitter(new() { StartDelaySeconds=1,RatePerSecond=0,Bursts=[new(0,1)] });
            e.Advance(.9,Identity);Check(e.Count==0,"Delay");
            e.Advance(.1,Identity);Check(e.Count==1,"Delayed burst");
            Throws<ArgumentOutOfRangeException>(()=>e.Advance(-1,Identity));
            Throws<ArgumentException>(()=>new SceneParticleEmitter(new() {LifetimeSeconds=new(0,1)}));
            Throws<ArgumentException>(()=>new SceneParticleEmitter(new() {Bursts=[new(5,1)]}));
            Throws<ArgumentException>(()=>new ParticleCurve(new(0,1),new(0,2)));
        });
        Console.WriteLine($"{passed} passed, {failed} failed");
        Environment.ExitCode=failed==0?0:1;
    }
}
