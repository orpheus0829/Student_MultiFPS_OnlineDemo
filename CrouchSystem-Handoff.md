# GunDemo 蹲姿系统交接

39 个独立 `.anim` 位于 `Assets/Resource/Animations/ThirdPerson/CrouchClips`，全部登记在 Addressables `Local_Common`。来源为 Rifle Additions 的 3 段、RunStrafeUpdate 的 25 段及原版 MovementAnimsetPro 的 11 段。Unity 自动生成的预览子片段已排除。

`PlayerThirdPerson.controller` 使用其中 7 段，覆盖进入蹲姿、蹲姿待机、起身和四向蹲走。其余 32 段可通过地址选用。

`PlayerMoveCtrl` 管理玩法蹲姿，镜头及动画读取其状态。`PlayerAnimationView` 在基础层偏离蹲姿时恢复蹲姿。蹲走与走路的脚步间隔及音高一致，本地自身脚步无距离衰减，AI 听觉半径为步行的 30%。

已核对 Unity 项目编译状态、39 个资源登记和控制器的 7 个片段槽位。单独的 Animator 检查覆盖了空中和站立状态覆盖后的蹲姿恢复。完整比赛里的主动跳跃、蹲着走下平台、蹲姿投掷、镜头和移速同步仍待实测。若第三人称仍切为站立，同帧检查 `PlayerMoveCtrl.IsCrouching`、动画帧的 `IsCrouching` 以及 Animator 基础层当前和下一状态。

## 完整 Addressables 地址

- `animation.player.crouch.enter`
- `animation.player.crouch.exit`
- `animation.player.crouch.idle`
- `animation.player.crouch.original.crouch_idle`
- `animation.player.crouch.original.crouch_walkfwdloop`
- `animation.player.crouch.original.crouch_walkfwdstart`
- `animation.player.crouch.original.crouch_walkfwdstart180_l`
- `animation.player.crouch.original.crouch_walkfwdstart180_r`
- `animation.player.crouch.original.crouch_walkfwdstart90_l`
- `animation.player.crouch.original.crouch_walkfwdstart90_r`
- `animation.player.crouch.original.crouch_walkfwdstop_lu`
- `animation.player.crouch.original.crouch_walkfwdstop_ru`
- `animation.player.crouch.original.crouch2idle`
- `animation.player.crouch.original.idle2crouch`
- `animation.player.crouch.strafe.crouch_turn90l_new`
- `animation.player.crouch.strafe.crouch_turn90r_new`
- `animation.player.crouch.strafe.crouch_walkbwdstart_new`
- `animation.player.crouch.strafe.crouch_walkbwdstop_lu_new`
- `animation.player.crouch.strafe.crouch_walkbwdstop_ru_new`
- `animation.player.crouch.strafe.crouch_walkfwdstart_new`
- `animation.player.crouch.strafe.crouch_walkfwdstop_lu_new`
- `animation.player.crouch.strafe.crouch_walkfwdstop_ru_new`
- `animation.player.crouch.strafe.crouch_walklt135_new`
- `animation.player.crouch.strafe.crouch_walklt45_new`
- `animation.player.crouch.strafe.crouch_walkltstart_new`
- `animation.player.crouch.strafe.crouch_walkltstop_lu_new`
- `animation.player.crouch.strafe.crouch_walkltstop_ru_new`
- `animation.player.crouch.strafe.crouch_walkrt135_new`
- `animation.player.crouch.strafe.crouch_walkrt45_new`
- `animation.player.crouch.strafe.crouch_walkrtstart_new`
- `animation.player.crouch.strafe.crouch_walkrtstop_lu_new`
- `animation.player.crouch.strafe.crouch_walkrtstop_ru_new`
- `animation.player.crouch.strafe.crouch2idle_new`
- `animation.player.crouch.strafe.crouchloop_new`
- `animation.player.crouch.strafe.idle2crouch_new`
- `animation.player.crouch.walk.backward`
- `animation.player.crouch.walk.forward`
- `animation.player.crouch.walk.left`
- `animation.player.crouch.walk.right`
