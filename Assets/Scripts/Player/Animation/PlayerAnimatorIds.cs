using UnityEngine;

/// <summary>Names and hashes used by the player Animator.</summary>
public static class PlayerAnimatorIds
{
    public const string JumpName = "Player_Jump";
    public const string VerticalVelocityName = "Player_VerticalVelocity";
    public const string AimName = "Player_Aim";
    public const string OnLadderName = "Player_OnLadder";
    public const string ClimbName = "Player_Climb";
    public const string LadderFacingRightName = "Player_LadderFacingRight";
    public const string QuickStepName = "Player_QuickStep";
    public const string RunSpeedName = "Player_RunSpeed";
    public const string FireName = "Player_Fire";
    public const string FiringName = "Player_Firing";
    public const string ReloadSpeedName = "Player_ReloadSpeed";
    public const string ReloadMagazineName = "Player_ReloadMagazine";
    public const string ReloadPistolName = "Player_ReloadPistol";
    public const string ReloadRifleName = "Player_ReloadRifle";
    public const string ReloadRoundByRoundName = "Player_ReloadRoundByRound";
    public const string ReloadCompleteName = "Player_ReloadComplete";
    public const string MeleeSlashName = "Player_MeleeSlash";
    public const string MeleeAttackActiveName = "Player_MeleeAttackActive";
    public const string HasRangedWeaponName = "Player_HasRangedWeapon";
    public const string LocomotionSpeedName = "Player_LocomotionSpeed";
    public const string KnifeAimReadyName = "Player_KnifeAimReady";
    public const string KnifeAimSlashName = "Player_KnifeAimSlash";
    public const string WalkPlaybackSpeedName = "Player_WalkPlaybackSpeed";
    public const string HurtName = "Player_Hurt";
    public const string BreathSpeedName = "Player_BreathSpeed";

    public static readonly int Jump = Animator.StringToHash(JumpName);
    public static readonly int VerticalVelocity = Animator.StringToHash(VerticalVelocityName);
    public static readonly int Aim = Animator.StringToHash(AimName);
    public static readonly int OnLadder = Animator.StringToHash(OnLadderName);
    public static readonly int Climb = Animator.StringToHash(ClimbName);
    public static readonly int LadderFacingRight = Animator.StringToHash(LadderFacingRightName);
    public static readonly int QuickStep = Animator.StringToHash(QuickStepName);
    public static readonly int RunSpeed = Animator.StringToHash(RunSpeedName);
    public static readonly int Fire = Animator.StringToHash(FireName);
    public static readonly int Firing = Animator.StringToHash(FiringName);
    public static readonly int ReloadSpeed = Animator.StringToHash(ReloadSpeedName);
    public static readonly int ReloadMagazine = Animator.StringToHash(ReloadMagazineName);
    public static readonly int ReloadPistol = Animator.StringToHash(ReloadPistolName);
    public static readonly int ReloadRifle = Animator.StringToHash(ReloadRifleName);
    public static readonly int ReloadRoundByRound = Animator.StringToHash(ReloadRoundByRoundName);
    public static readonly int ReloadComplete = Animator.StringToHash(ReloadCompleteName);
    public static readonly int MeleeSlash = Animator.StringToHash(MeleeSlashName);
    public static readonly int MeleeAttackActive = Animator.StringToHash(MeleeAttackActiveName);
    public static readonly int HasRangedWeapon = Animator.StringToHash(HasRangedWeaponName);
    public static readonly int LocomotionSpeed = Animator.StringToHash(LocomotionSpeedName);
    public static readonly int KnifeAimReady = Animator.StringToHash(KnifeAimReadyName);
    public static readonly int KnifeAimSlash = Animator.StringToHash(KnifeAimSlashName);
    public static readonly int WalkPlaybackSpeed = Animator.StringToHash(WalkPlaybackSpeedName);
    public static readonly int Hurt = Animator.StringToHash(HurtName);
    public static readonly int BreathSpeed = Animator.StringToHash(BreathSpeedName);

    public const string LadderLayer = "Ladder";
    public const string WeaponActionsLayer = "WeaponActions";
    public const string HitReactionLayer = "HitReaction";
    public const string AdditiveBreathingLayer = "AdditiveBreathing";
    public const string AdditiveImpulseLayer = "AdditiveImpulse";
    public const string RecoveryPath = "Base Layer.Player_Recovery";
    public const string GetUpFaceUpPath = "Base Layer.Player_GetUp_FaceUp";
    public const string GetUpFaceDownPath = "Base Layer.Player_GetUp_FaceDown";
    public const string BreathingPath = "AdditiveBreathing.Player_Additive_Breathing";
    public const string ImpulseNonePath = "AdditiveImpulse.Player_Additive_None";
    public const string LandImpactPath = "AdditiveImpulse.Player_Additive_LandImpact";
    public const string ShotKickPath = "AdditiveImpulse.Player_Additive_ShotKick";
    public const string MeleeImpactPath = "AdditiveImpulse.Player_Additive_MeleeImpact";
    public static readonly int Recovery = Animator.StringToHash(RecoveryPath);
    public static readonly int GetUpFaceUp = Animator.StringToHash(GetUpFaceUpPath);
    public static readonly int GetUpFaceDown = Animator.StringToHash(GetUpFaceDownPath);
    public static readonly int Breathing = Animator.StringToHash(BreathingPath);
    public static readonly int ImpulseNone = Animator.StringToHash(ImpulseNonePath);
    public static readonly int LandImpact = Animator.StringToHash(LandImpactPath);
    public static readonly int ShotKick = Animator.StringToHash(ShotKickPath);
    public static readonly int MeleeImpact = Animator.StringToHash(MeleeImpactPath);
}
