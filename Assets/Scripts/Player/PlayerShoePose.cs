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
        left.Limit(owner.ShoeFacing);
        right.Limit(owner.ShoeFacing);
    }

    private sealed class Shoe
    {
        internal LimbSolver2D solver;
        private Transform heel, ball;
        private Quaternion oldHeel, oldBall, newHeel, newBall;

        internal void Limit(int facing)
        {
            if (solver == null || !solver.isActiveAndEnabled || solver.weight <= 0f) return;
            var chain = solver.GetChain(0);
            if (!chain.isValid || chain.transforms.Length != 3) return;
            var bones = chain.transforms;
            Vector2 first = bones[1].position - bones[0].position;
            Vector2 second = bones[2].position - bones[1].position;
            float bend = Vector2.SignedAngle(first, second);
            const float maxBend = 5f;
            heel = bones[0];
            ball = bones[1];
            oldHeel = heel.localRotation;
            oldBall = ball.localRotation;
            Vector2 direction = first + second;
            if (direction.sqrMagnitude < 0.0001f && chain.target != null)
                direction = chain.target.position - heel.position;
            if (Mathf.Abs(bend) > maxBend)
                ball.Rotate(Vector3.forward, Mathf.Clamp(bend, -maxBend, maxBend) - bend, Space.World);

            // A straight sole can still fold against the shin. Measure from the
            // calf's neutral perpendicular to avoid the +/-180 seam on flips.
            Vector2 shin = heel.position - heel.parent.position;
            Vector2 neutral = Vector2.Perpendicular(shin) * facing;
            float ankle = Vector2.SignedAngle(neutral, direction) * facing;
            float pitch = Mathf.Clamp(ankle, -42f, 28f);
            Vector2 solved = bones[2].position - heel.position;
            float correction = Vector2.SignedAngle(solved, neutral) + pitch * facing;
            heel.Rotate(Vector3.forward, correction, Space.World);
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
