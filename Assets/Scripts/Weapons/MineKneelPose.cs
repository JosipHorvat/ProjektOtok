using UnityEngine;

// A temporary layer applied after locomotion IK and before SpriteSkin.
internal sealed class MineKneelPose
{
    private readonly Transform root;
    private readonly Transform[] bones;
    private readonly Quaternion[] saved;
    private Vector3 pelvisPosition;
    private bool applied;

    public MineKneelPose(Player player)
    {
        root = player.transform;
        var animator = player.GetComponentInChildren<Animator>(true);
        var pelvis = animator.transform.Find("root/pelvis");
        var abdomen = pelvis.Find("abdomen");
        var chest = abdomen.Find("chest");
        var near = chest.Find("shoulder_l/arm_l");
        var far = chest.Find("shoulder_r/arm_r");
        var rear = pelvis.Find("hip/thigh_l");
        var front = pelvis.Find("hip/thigh_r");
        bones = new[] { pelvis, abdomen, chest, chest.Find("neck_1"),
            rear, rear.Find("calf_l"), rear.Find("calf_l/foot_01_l"),
            front, front.Find("calf_r"), front.Find("calf_r/foot_01_r"),
            near, near.Find("forearm_l"), near.Find("forearm_l/hand_l"),
            far, far.Find("forearm_r"), far.Find("forearm_r/hand_r"), near.parent };
        saved = new Quaternion[bones.Length];
    }

    public void Restore()
    {
        if (!applied) return;
        bones[0].localPosition = pelvisPosition;
        for (int i=0;i<bones.Length;i++) bones[i].localRotation = saved[i];
        applied = false;
    }

    public Vector3 Palm => bones[12].position + bones[12].right * .09f;
    public Quaternion Wrist => bones[12].rotation;

    private void Capture()
    {
        Restore();
        pelvisPosition = bones[0].localPosition;
        for (int i=0;i<bones.Length;i++) saved[i] = bones[i].localRotation;
        applied = true;
    }

    public void Carry(float weight, float ready, float sway)
    {
        Capture();
        Cradle(weight,ready,sway);
    }

    private void Cradle(float weight, float ready, float sway)
    {
        // Keep the near elbow low, bringing the palm forward to present the mine.
        Rotate(10,-53f + 14f*ready + sway*2f,weight);
        Rotate(11,21f - 18f*ready - sway*3f,weight);
        Rotate(12,5f - 9f*ready + sway*1.5f,weight);
    }

    public void Apply(Vector2 feet, Vector2 target, Vector2 up, float t)
    {
        Capture();
        float rise = Ease(.41f,.68f,t);
        float drop = Ease(0,.29f,t)*(1-rise);
        float lean = Ease(.045f,.35f,t)*(1-Ease(.405f,.62f,t));
        float reach = Ease(.09f,.375f,t)*(1-Ease(.415f,.59f,t));
        float slope = Vector2.SignedAngle(Vector2.up,up) * Mathf.Sign(root.right.x);
        Vector2 forward = new Vector2(up.y,-up.x) * Mathf.Sign(root.right.x);
        float shift = Mathf.Clamp(Vector2.Distance(feet,target) - .59f,.04f,.29f);
        Vector2 hips = feet + up * (.415f-.035f*lean) + forward * shift;
        bones[0].position = Vector3.Lerp(bones[0].position,new Vector3(hips.x,hips.y,bones[0].position.z),drop);
        Rotate(1,35+slope,lean);
        Rotate(2,15+slope,lean);
        Rotate(3,62+slope,lean);
        // Rear knee takes the weight while the other foot stays ahead of the hips.
        Rotate(4,-74+slope,drop);
        Rotate(5,-174+slope,drop);
        Rotate(6,-67+slope,drop);
        Rotate(7,6+slope,drop);
        Rotate(8,-85+slope,drop);
        Rotate(9,slope,drop);
        Rotate(13,-63+slope,lean);
        Rotate(14,-123+slope,lean);
        Rotate(15,-110+slope,lean);
        // Keep the shoulder on the same arc as the torso passes the 180-degree seam.
        Transform shoulder = bones[16];
        Vector3 axisLocal = root.InverseTransformDirection(shoulder.right);
        float start = Mathf.Repeat(Mathf.Atan2(axisLocal.y,axisLocal.x)*Mathf.Rad2Deg,360f);
        shoulder.rotation = root.rotation * Quaternion.Euler(0,0,Mathf.Lerp(start,314f+slope,reach));
        Cradle(1f-Ease(.39f,.55f,t),1f,0f);
        Vector2 delta = root.InverseTransformDirection(target + up*.13f - (Vector2)bones[10].position);
        float a = Vector3.Distance(bones[10].position,bones[11].position);
        float b = Vector3.Distance(bones[11].position,bones[12].position)+.09f;
        float d = Mathf.Clamp(delta.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
        float axis = Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
        float upper = axis - Mathf.Acos(Mathf.Clamp((a*a+d*d-b*b)/(2*a*d),-1f,1f))*Mathf.Rad2Deg;
        float lower = axis + Mathf.Acos(Mathf.Clamp((b*b+d*d-a*a)/(2*b*d),-1f,1f))*Mathf.Rad2Deg;
        Rotate(10,upper,reach);
        Rotate(11,lower,reach);
        Rotate(12,lower,reach);
    }

    private void Rotate(int index, float angle, float weight)
    {
        var bone = bones[index];
        bone.rotation = Quaternion.Slerp(bone.rotation,root.rotation*Quaternion.Euler(0,0,angle),weight);
    }

    private static float Ease(float from,float to,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));
}
