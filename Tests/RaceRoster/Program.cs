using LUO.Game.Gameplay;

int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name);
    passed++;
}

var race = new RaceSession();
var events = new List<string>();
race.Started += () => events.Add("start");
race.RacerFinished += f => events.Add($"finish {f.Racer} {f.Placement}");
race.Ended += () => events.Add("end");

Check(race.Racers.Count == 0 && !race.Finish("local"), "empty initial roster and inactive guard");
race.Begin();
race.Tick(.25f);
Check(race.Finish(RaceSession.LocalRacer) && !race.Active, "unregistered local finish ends empty roster race");
Check(events.SequenceEqual(new[] { "start", "finish local 1", "end" }) && race.Finishes.Single().Seconds == .25,
    "finish event precedes end and records elapsed time");

race.Reset(); events.Clear();
Check(race.Register("a") && race.Register("b") && race.Register("c") && !race.Register("a"), "unique registration");
race.Begin(); race.Tick(.5f);
Check(race.Finish("a") && !race.Finish("a"), "duplicate finish rejected while active");
Check(race.Unregister("a") && race.Finishes.Single().Racer == "a" && race.Active,
    "removing a finisher retains result");
Check(race.Unregister("c") && race.Active && !race.Unregister("c"), "removing a participant does not end race");
race.Tick(.25f);
Check(race.Finish("outside") && !race.Active, "unregistered finisher counts toward roster threshold");
Check(events.SequenceEqual(new[] { "start", "finish a 1", "finish outside 2", "end" }) &&
    race.Finishes.Single(f => f.Racer == "outside").Seconds == .75, "placement and time survive roster changes");

race.Begin();
Check(race.Active && race.Seconds == 0 && race.Finishes.Count == 0 && race.Racers.SequenceEqual(new[] { "b" }),
    "restart preserves roster and clears results");
Check(race.Unregister("b") && race.Active && race.Finish("b") && !race.Active, "empty roster uses minimum threshold one");
race.Reset();
Check(!race.Active && race.Seconds == 0 && race.Racers.Count == 0 && race.Finishes.Count == 0, "reset clears session");
Console.WriteLine($"{passed} checks passed");
