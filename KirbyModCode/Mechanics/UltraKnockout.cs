using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace KirbyMod.Mechanics;

/// <summary>
/// Ultra card knockouts (DESIGN.md, 究极卡): an enemy killed by the attack of a rare Ultra card (Ultra Sword, Monster
/// Flame, Ultimate Beam) gets no death animation. Its health bar, powers, name and intents vanish, and its body
/// flies off spinning, bounces off the screen's edges 6 to 8 times while slowing down to 60% of its starting speed,
/// then fades out. Enemies that are not removed
/// from combat, or that have their own death sequence (the game's ShouldDisappearFromDoom list), die normally.
/// Purely visual: the death itself is the game's own (UltraKnockoutPatch replaces only NCreature.StartDeathAnim).
/// </summary>
public static class UltraKnockout
{
    private static Creature? _attacker;
    private static int _depth;

    /// <summary>Runs an Ultra card's attack; enemies it kills are knocked out.</summary>
    public static async Task During(Creature attacker, Func<Task> attack)
    {
        var previous = _attacker;
        _attacker = attacker;
        _depth++;
        try
        {
            await attack();
        }
        finally
        {
            _depth--;
            _attacker = previous;
        }
    }

    private const float Speed = 3600f;             // px per second at the start
    private const float EndSpeedShare = 0.6f;      // the speed falls steadily to this share of it by the end
    private const float SpinPerSecond = 2.5f;      // turns per second
    private const int MinBounces = 6, MaxBounces = 8;
    private const float VanishSeconds = 0.3f;      // after the last bounce: fades out (keeps its size)
    private const float HitboxShare = 0.35f;       // of the hitbox size: how far the body may cross the edge

    /// <summary>
    /// Starts the knockout instead of <paramref name="node" />'s death animation, if it applies. Returns the
    /// animation's length (what StartDeathAnim returns), or null to let the normal death animation play.
    /// </summary>
    public static float? TryStart(NCreature node, bool shouldRemove)
    {
        var creature = node.Entity;
        var room = NCombatRoom.Instance;
        if (_depth == 0 || !shouldRemove || room == null || NonInteractiveMode.IsActive
            || creature.Side != CombatSide.Enemy || creature.Monster is not { ShouldDisappearFromDoom: true } monster
            || node.DeathAnimationTask is { IsCompleted: false })
            return null;

        // What StartDeathAnim does besides the animation: no more focus or clicks, death sound.
        node.DisableInteractionForDeath();
        if (monster.HasDeathSfx)
            SfxCmd.PlayDeath(monster);

        // No health bar, powers, name, intents or selection reticle on the flying body.
        foreach (var path in new[] { "%HealthBar", "%SelectionReticle" })
            if (node.GetNodeOrNull<CanvasItem>(path) is { } ui)
                ui.Visible = false;
        node.IntentContainer.Visible = false;
        // Above the other creatures while it flies around.
        node.GetParent()?.MoveChild(node, -1);

        var rng = new Random();  // purely visual, not the game's RNG
        var visible = room.GetViewport().GetVisibleRect();
        var hitbox = node.Hitbox.GetGlobalRect();
        var half = (hitbox.Size * HitboxShare).Clamp(Vector2.Zero, visible.Size * 0.45f);
        var min = visible.Position + half;
        var max = visible.End - half;
        var from = hitbox.GetCenter();
        var start = from.Clamp(min, max);

        // Up and away from the attacker, 25-55 degrees above the horizontal.
        var attackerX = _attacker?.GetCreatureNode()?.Hitbox.GetGlobalRect().GetCenter().X ?? visible.Position.X;
        var side = from.X >= attackerX ? 1f : -1f;
        var angle = Mathf.DegToRad(25f + rng.NextSingle() * 30f);
        var direction = new Vector2(side * Mathf.Cos(angle), -Mathf.Sin(angle));

        // The path, by distance travelled: straight lines between bounces, then a last stretch while it fades out.
        var bounces = rng.Next(MinBounces, MaxBounces + 1);
        var segments = new List<(float Start, Vector2 From, Vector2 Direction)>();
        var travelled = 0f;
        var position = start;
        for (var i = 0; i < bounces; i++)
        {
            var tx = direction.X > 0 ? (max.X - position.X) / direction.X
                : direction.X < 0 ? (min.X - position.X) / direction.X : float.PositiveInfinity;
            var ty = direction.Y > 0 ? (max.Y - position.Y) / direction.Y
                : direction.Y < 0 ? (min.Y - position.Y) / direction.Y : float.PositiveInfinity;
            var length = Math.Max(Math.Min(tx, ty), 0f);
            segments.Add((travelled, position, direction));
            travelled += length;
            position += direction * length;
            if (tx <= ty) direction.X = -direction.X;
            if (ty <= tx) direction.Y = -direction.Y;
        }
        segments.Add((travelled, position, direction));

        // The speed falls linearly with time from Speed to EndSpeedShare of it at the end (total), so the distance
        // travelled by time t is Speed * (t - k t^2 / (2 total)), k = 1 - EndSpeedShare. The last bounce comes
        // VanishSeconds before the end: total is solved for that (bisection; the distance grows with total).
        const float k = 1f - EndSpeedShare;
        static float Distance(float t, float total) => Speed * (t - k * t * t / (2f * total));
        float lo = VanishSeconds, hi = VanishSeconds + travelled / (Speed * EndSpeedShare) + 1f;
        for (var i = 0; i < 40; i++)
        {
            var mid = (lo + hi) / 2f;
            if (Distance(mid - VanishSeconds, mid) < travelled) lo = mid; else hi = mid;
        }
        var total = hi;
        var flight = total - VanishSeconds;

        // Each frame the body's own centre is put on the path, whatever its scale and rotation (as in Swallow).
        var parentInverse = (node.GetParent() as CanvasItem)?.GetGlobalTransform().AffineInverse() ?? Transform2D.Identity;
        var centre = node.GetGlobalTransform().AffineInverse() * from;
        var startScale = node.Scale;
        var startRotation = node.Rotation;
        node.PivotOffset = Vector2.Zero;

        void Step(float t)
        {
            var distance = Distance(t, total);
            var segment = segments.Last(s => s.Start <= distance);
            var point = segment.From + segment.Direction * (distance - segment.Start);
            // The first moment it leaves its spot, if it stood too close to an edge to bounce from there.
            if (t < 0.05f)
                point = from.Lerp(point, t / 0.05f);
            var rotation = startRotation + side * Mathf.Tau * SpinPerSecond * t;
            node.Rotation = rotation;
            node.Modulate = new Color(1f, 1f, 1f, t <= flight ? 1f : 1f - (t - flight) / VanishSeconds);
            var body = new Transform2D(rotation, startScale, 0f, Vector2.Zero) * centre;
            node.Position = parentInverse * point - body;
        }

        var tween = node.CreateTween();
        tween.TweenMethod(Callable.From<float>(Step), 0f, total, total);
        tween.TweenCallback(Callable.From(node.QueueFree));
        node.DeathAnimationTask = WaitFor(node, tween);
        Entry.Logger.Info($"[Knockout] {monster.Id.Entry}: {bounces} bounces, {total:0.00}s");
        return total;
    }

    private static async Task WaitFor(Node owner, Tween tween) =>
        await owner.ToSignal(tween, Tween.SignalName.Finished);
}
