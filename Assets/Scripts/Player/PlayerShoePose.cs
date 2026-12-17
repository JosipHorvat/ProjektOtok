using UnityEngine;
using UnityEngine.U2D.IK;

// IKManager2D runs at -10 and SpriteSkin at +10. Limit the solved boot bend
// without changing the ankle position or feeding a modified pose into the next solve.
[DefaultExecutionOrder(-9)]
public sealed class PlayerShoePose : MonoBehaviour
{
    private PlayerLocomotionIKController owner;
    private readonly Shoe left = new Shoe();
    private readonly Shoe right = new Shoe();

    internal void Initialize(PlayerLocomotionIKController controller, LimbSolver2D l, LimbSolver2D r)
    {
        owner = controller;
        left.solver = l;
        right.solver = r;
    }

    private void Update() => Restore();
    private void OnDisable() => Restore();
    private void Restore()
    {
        left.Restore();
        right.Restore();
    }

    private void LateUpdate()
    {
        if (owner == null || !owner.isActiveAndEnabled || !owner.StabilizeShoes) return;
        left.Limit();
        right.Limit();
    }

    private sealed class Shoe
    {
        internal LimbSolver2D solver;
        private Transform heel, ball;
        private Quaternion oldHeel, oldBall, newHeel, newBall;

        internal void Limit()
        {
            if (solver == null || !solver.isActiveAndEnabled || solver.weight <= 0f) return;
            var chain = solver.GetChain(0);
            if (!chain.isValid || chain.transforms.Length != 3) return;
            var bones = chain.transforms;
            Vector2 first = bones[1].position - bones[0].position;
            Vector2 second = bones[2].position - bones[1].position;
            float bend = Vector2.SignedAngle(first, second);
            const float maxBend = 14f;
            if (Mathf.Abs(bend) <= maxBend) return;
            heel = bones[0];
            ball = bones[1];
            oldHeel = heel.localRotation;
            oldBall = ball.localRotation;
            Vector2 direction = first + second;
            if (direction.sqrMagnitude < 0.0001f && chain.target != null)
                direction = chain.target.position - heel.position;
            ball.Rotate(Vector3.forward, Mathf.Clamp(bend, -maxBend, maxBend) - bend, Space.World);
            // Keep the solved sole angle on ramps and during toe-off.
            heel.Rotate(Vector3.forward, Vector2.SignedAngle(bones[2].position - heel.position, direction), Space.World);
            newHeel = heel.localRotation;
            newBall = ball.localRotation;
        }

        internal void Restore()
        {
            if (heel != null && heel.localRotation == newHeel) heel.localRotation = oldHeel;
            if (ball != null && ball.localRotation == newBall) ball.localRotation = oldBall;
            heel = ball = null;
        }
    }
}
