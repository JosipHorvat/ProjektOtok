using UnityEngine;

/// <summary>Implemented by characters that can be thrown into a temporary ragdoll by charges, explosions, or other heavy impacts.</summary>
public interface IKnockdownReceiver2D
{
    /// <summary>Whether the receiver is currently knocked down and should ignore further impacts.</summary>
    bool IsKnockedDown { get; }

    /// <summary>Attempts to knock the receiver down.</summary>
    /// <param name="hitPoint">World-space point of impact.</param>
    /// <param name="hitDirection">Direction the receiver should be launched.</param>
    /// <param name="impulse">Launch speed in units per second; zero or less uses the receiver's configured default.</param>
    /// <returns>True when the knockdown started.</returns>
    bool TryKnockdown(Vector2 hitPoint, Vector2 hitDirection, float impulse);
}
