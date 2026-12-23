using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PlayerMovementPlayModeTests
{
    private int _previousCaptureFramerate;

    [SetUp]
    public void SetFrameTiming()
    {
        _previousCaptureFramerate = Time.captureFramerate;
        Time.captureFramerate = 60;
    }

    [TearDown]
    public void RestoreFrameTiming()
    {
        Time.captureFramerate = _previousCaptureFramerate;
    }

    [UnityTest]
    public IEnumerator SprintHeldDuringAimStartsAfterAimEnds()
    {
        Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
        Type aimType = Type.GetType("PlayerAimCtrl, Assembly-CSharp");
        Type dataType = Type.GetType("PlayerDataSO, Assembly-CSharp");
        Type actionSetType = Type.GetType("CharacterActionSetSO, Assembly-CSharp");
        Type weaponType = Type.GetType("WeaponDefinitionSO, Assembly-CSharp");
        Type phaseType = Type.GetType("PlayerInputPhase, Assembly-CSharp");
        Assert.That(moveType, Is.Not.Null);
        Assert.That(aimType, Is.Not.Null);
        Assert.That(weaponType, Is.Not.Null);
        Assert.That(phaseType, Is.Not.Null);

        GameObject player = new GameObject("瞄准疾跑测试玩家");
        player.AddComponent<CharacterController>();
        Component aim = player.AddComponent(aimType);
        Component move = player.AddComponent(moveType);
        ScriptableObject data = ScriptableObject.CreateInstance(dataType);
        ScriptableObject actionSet = ScriptableObject.CreateInstance(actionSetType);
        ScriptableObject weapon = ScriptableObject.CreateInstance(weaponType);
        SetField(move, "_playerData", data);
        SetField(move, "_actionSet", actionSet);
        Invoke(aim, "SetWeaponData", weapon);
        Invoke(move, "SetMoveInput", Vector2.up);

        Invoke(aim, "ReceiveAimInput", Enum.Parse(phaseType, "Started"));
        Invoke(move, "SetSprintInput", true);
        Assert.That(GetBool(move, "IsSprinting"), Is.False,
            "开镜时按住疾跑不能进入疾跑状态");
        Invoke(move, "SetMoveInput", Vector2.down);
        Invoke(move, "SetMoveInput", Vector2.up);
        Assert.That(GetBool(move, "IsSprinting"), Is.False,
            "开镜期间改变移动方向仍不能疾跑");

        Invoke(aim, "ReceiveAimInput", Enum.Parse(phaseType, "Canceled"));
        yield return null;
        Assert.That(GetBool(move, "IsSprinting"), Is.True,
            "退镜后仍按住疾跑，应直接开始疾跑");

        UnityEngine.Object.Destroy(player);
        UnityEngine.Object.Destroy(data);
        UnityEngine.Object.Destroy(actionSet);
        UnityEngine.Object.Destroy(weapon);
    }

    [UnityTest]
    public IEnumerator SlideResumesSprintOnlyWhileSprintInputIsHeld()
    {
        Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
        Type dataType = Type.GetType("PlayerDataSO, Assembly-CSharp");
        Type actionSetType = Type.GetType("CharacterActionSetSO, Assembly-CSharp");
        Assert.That(moveType, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        Assert.That(actionSetType, Is.Not.Null);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(1020f, -0.25f, 1000f);
        ground.transform.localScale = new Vector3(60f, 0.5f, 60f);

        GameObject player = new GameObject("滑铲疾跑恢复测试玩家");
        player.transform.position = new Vector3(1000f, 0f, 1000f);
        CharacterController characterController = player.AddComponent<CharacterController>();
        characterController.height = 1.5f;
        characterController.center = new Vector3(0f, 0.75f, 0f);
        Component move = player.AddComponent(moveType);
        ScriptableObject data = ScriptableObject.CreateInstance(dataType);
        ScriptableObject actionSet = ScriptableObject.CreateInstance(actionSetType);
        SetField(move, "_playerData", data);
        SetField(move, "_actionSet", actionSet);

        yield return null;
        float groundingDeadline = Time.time + 0.5f;
        while (!characterController.isGrounded && Time.time < groundingDeadline)
        {
            yield return null;
        }
        Assert.That(characterController.isGrounded, Is.True);

        Invoke(move, "SetMoveInput", Vector2.up);
        Invoke(move, "SetSprintInput", true);
        for (int frame = 0; frame < 12; frame++)
        {
            yield return null;
        }

        Assert.That(InvokeBool(move, "TryStartSlide"), Is.True);
        Assert.That(GetBool(move, "IsSprinting"), Is.False);
        yield return new WaitForSeconds(1.2f);
        Assert.That(GetBool(move, "IsSliding"), Is.False);
        Assert.That(GetBool(move, "IsSprinting"), Is.True,
            "持续按住疾跑时，滑铲结束应恢复疾跑");

        Assert.That(InvokeBool(move, "TryStartSlide"), Is.True);
        Invoke(move, "SetSprintInput", false);
        yield return new WaitForSeconds(1.2f);
        Assert.That(GetBool(move, "IsSliding"), Is.False);
        Assert.That(GetBool(move, "IsSprinting"), Is.False,
            "滑铲中松开疾跑后，不应自动恢复疾跑");

        UnityEngine.Object.Destroy(player);
        UnityEngine.Object.Destroy(ground);
        UnityEngine.Object.Destroy(data);
        UnityEngine.Object.Destroy(actionSet);
    }

    [UnityTest]
    public IEnumerator LateralSprintCanBufferSlideThroughAirborneAimCancel()
    {
        Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
        Type dataType = Type.GetType("PlayerDataSO, Assembly-CSharp");
        Type actionSetType = Type.GetType("CharacterActionSetSO, Assembly-CSharp");
        Assert.That(moveType, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        Assert.That(actionSetType, Is.Not.Null);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "测试地面";
        ground.transform.position = new Vector3(1000f, -0.25f, 1000f);
        ground.transform.localScale = new Vector3(20f, 0.5f, 20f);

        GameObject player = new GameObject("移动测试玩家");
        player.transform.position = new Vector3(1000f, 0f, 1000f);
        CharacterController characterController = player.AddComponent<CharacterController>();
        characterController.height = 1.5f;
        characterController.center = new Vector3(0f, 0.75f, 0f);
        Component move = player.AddComponent(moveType);
        ScriptableObject data = ScriptableObject.CreateInstance(dataType);
        ScriptableObject actionSet = ScriptableObject.CreateInstance(actionSetType);
        SetField(move, "_playerData", data);
        SetField(move, "_actionSet", actionSet);

        int slideCount = 0;
        EventInfo slideStarted = moveType.GetEvent("SlideStarted");
        Action onSlide = () => slideCount++;
        slideStarted.AddEventHandler(move, onSlide);

        yield return null;
        float groundingDeadline = Time.time + 0.5f;
        while (!characterController.isGrounded && Time.time < groundingDeadline)
        {
            yield return null;
        }
        Assert.That(characterController.isGrounded, Is.True);

        Invoke(move, "SetMoveInput", Vector2.right);
        Invoke(move, "SetSprintInput", true);
        Assert.That(GetBool(move, "IsSprinting"), Is.True, "纯横移应允许疾跑");
        for (int frame = 0; frame < 12; frame++)
        {
            yield return null;
        }

        Assert.That(InvokeBool(move, "TryJumpOrVault"), Is.True);
        Invoke(move, "SetSprintInput", false);
        Assert.That(GetBool(move, "IsSprinting"), Is.False);
        Assert.That(InvokeBool(move, "TryStartSlide"), Is.True,
            "空中取消疾跑后，滑铲键应被预输入缓存接收");
        Assert.That(GetBool(move, "IsSliding"), Is.False);

        float slideDeadline = Time.time + 2f;
        while (!GetBool(move, "IsSliding") && Time.time < slideDeadline)
        {
            yield return null;
        }
        Assert.That(GetBool(move, "IsSliding"), Is.True, "落地后应开始滑铲");
        Assert.That(slideCount, Is.EqualTo(1), "落地滑铲应只发送一次 SlideStarted");

        slideStarted.RemoveEventHandler(move, onSlide);
        UnityEngine.Object.Destroy(player);
        UnityEngine.Object.Destroy(ground);
        UnityEngine.Object.Destroy(data);
        UnityEngine.Object.Destroy(actionSet);
    }

    [UnityTest]
    public IEnumerator DescendingShortStairsKeepsGroundedWithoutMaskingJumpsOrDrops()
    {
        Type moveType = Type.GetType("PlayerMoveCtrl, Assembly-CSharp");
        Type dataType = Type.GetType("PlayerDataSO, Assembly-CSharp");
        Type actionSetType = Type.GetType("CharacterActionSetSO, Assembly-CSharp");
        Assert.That(moveType, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        Assert.That(actionSetType, Is.Not.Null);

        const float baseX = 1000f;
        const float baseZ = 1000f;
        const int stepCount = 14;
        const float stepDepth = 0.45f;
        const float stepHeight = 0.18f;
        GameObject[] steps = new GameObject[stepCount];
        for (int i = 0; i < stepCount; i++)
        {
            float top = -i * stepHeight;
            float startZ = baseZ - 0.5f + i * stepDepth;
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.transform.position = new Vector3(baseX, top - 0.1f, startZ + stepDepth * 0.5f);
            step.transform.localScale = new Vector3(2f, 0.2f, stepDepth);
            steps[i] = step;
        }

        GameObject player = new GameObject("楼梯下行接地测试玩家");
        player.transform.position = new Vector3(baseX, 0f, baseZ - 0.3f);
        CharacterController controller = player.AddComponent<CharacterController>();
        controller.height = 1.5f;
        controller.radius = 0.3f;
        controller.center = new Vector3(0f, 0.75f, 0f);
        controller.stepOffset = 0.3f;
        Component move = player.AddComponent(moveType);
        ScriptableObject data = ScriptableObject.CreateInstance(dataType);
        ScriptableObject actionSet = ScriptableObject.CreateInstance(actionSetType);
        SetField(move, "_playerData", data);
        SetField(move, "_actionSet", actionSet);

        float groundingDeadline = Time.time + 0.5f;
        while (!GetBool(move, "IsGrounded") && Time.time < groundingDeadline)
        {
            yield return null;
        }
        Assert.That(GetBool(move, "IsGrounded"), Is.True);

        Invoke(move, "SetMoveInput", Vector2.up);
        int airborneFrames = 0;
        float movementDeadline = Time.time + 3f;
        while (player.transform.position.z < baseZ + (stepCount - 2) * stepDepth &&
            Time.time < movementDeadline)
        {
            yield return null;
            if (!GetBool(move, "IsGrounded"))
            {
                airborneFrames++;
            }
        }

        Assert.That(player.transform.position.z, Is.GreaterThanOrEqualTo(
            baseZ + (stepCount - 2) * stepDepth - 0.1f), "测试角色应完整通过连续楼梯");
        Assert.That(airborneFrames, Is.EqualTo(0), "连续低台阶下行不应反复切入空中动作");

        UnityEngine.Object.Destroy(player);
        UnityEngine.Object.Destroy(data);
        UnityEngine.Object.Destroy(actionSet);
        foreach (GameObject step in steps)
        {
            UnityEngine.Object.Destroy(step);
        }

        GameObject jumpGround = GameObject.CreatePrimitive(PrimitiveType.Cube);
        jumpGround.transform.position = new Vector3(baseX + 20f, -0.25f, baseZ);
        jumpGround.transform.localScale = new Vector3(2f, 0.5f, 4f);
        GameObject jumper = new GameObject("跳跃接地排除测试玩家");
        jumper.transform.position = new Vector3(baseX + 20f, 0f, baseZ);
        CharacterController jumpController = jumper.AddComponent<CharacterController>();
        jumpController.height = 1.5f;
        jumpController.radius = 0.3f;
        jumpController.center = new Vector3(0f, 0.75f, 0f);
        Component jumpMove = jumper.AddComponent(moveType);
        ScriptableObject jumpData = ScriptableObject.CreateInstance(dataType);
        ScriptableObject jumpActionSet = ScriptableObject.CreateInstance(actionSetType);
        SetField(jumpMove, "_playerData", jumpData);
        SetField(jumpMove, "_actionSet", jumpActionSet);
        float jumpGroundingDeadline = Time.time + 0.5f;
        while (!GetBool(jumpMove, "IsGrounded") && Time.time < jumpGroundingDeadline)
        {
            yield return null;
        }
        Assert.That(InvokeBool(jumpMove, "TryJumpOrVault"), Is.True);
        yield return null;
        Assert.That(GetBool(jumpMove, "IsGrounded"), Is.False, "主动跳跃不能被下方支撑检测吸附");
        Assert.That(GetBool(jumpMove, "IsJumping"), Is.True);

        UnityEngine.Object.Destroy(jumper);
        UnityEngine.Object.Destroy(jumpGround);
        UnityEngine.Object.Destroy(jumpData);
        UnityEngine.Object.Destroy(jumpActionSet);

        GameObject ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ledge.transform.position = new Vector3(baseX + 40f, -0.25f, baseZ);
        ledge.transform.localScale = new Vector3(2f, 0.5f, 2f);
        GameObject fallingPlayer = new GameObject("高落差接地排除测试玩家");
        fallingPlayer.transform.position = new Vector3(baseX + 40f, 0f, baseZ + 0.4f);
        CharacterController fallingController = fallingPlayer.AddComponent<CharacterController>();
        fallingController.height = 1.5f;
        fallingController.radius = 0.3f;
        fallingController.center = new Vector3(0f, 0.75f, 0f);
        Component fallingMove = fallingPlayer.AddComponent(moveType);
        ScriptableObject fallingData = ScriptableObject.CreateInstance(dataType);
        ScriptableObject fallingActionSet = ScriptableObject.CreateInstance(actionSetType);
        SetField(fallingMove, "_playerData", fallingData);
        SetField(fallingMove, "_actionSet", fallingActionSet);
        float fallGroundingDeadline = Time.time + 0.5f;
        while (!GetBool(fallingMove, "IsGrounded") && Time.time < fallGroundingDeadline)
        {
            yield return null;
        }
        Invoke(fallingMove, "SetMoveInput", Vector2.up);
        float fallDeadline = Time.time + 1.5f;
        while (fallingPlayer.transform.position.y > -0.5f && Time.time < fallDeadline)
        {
            yield return null;
        }
        Assert.That(GetBool(fallingMove, "IsGrounded"), Is.False, "离开高台后应进入真实下落状态");

        UnityEngine.Object.Destroy(fallingPlayer);
        UnityEngine.Object.Destroy(ledge);
        UnityEngine.Object.Destroy(fallingData);
        UnityEngine.Object.Destroy(fallingActionSet);
    }

    private static void SetField(Component component, string fieldName, object value)
    {
        FieldInfo field = component.GetType().GetField(
            fieldName,
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(field, Is.Not.Null, fieldName);
        field.SetValue(component, value);
    }

    private static object Invoke(Component component, string methodName, params object[] args)
    {
        MethodInfo method = component.GetType().GetMethod(methodName);
        Assert.That(method, Is.Not.Null, methodName);
        return method.Invoke(component, args);
    }

    private static bool InvokeBool(Component component, string methodName)
    {
        return (bool)Invoke(component, methodName);
    }

    private static bool GetBool(Component component, string propertyName)
    {
        PropertyInfo property = component.GetType().GetProperty(propertyName);
        Assert.That(property, Is.Not.Null, propertyName);
        return (bool)property.GetValue(component);
    }
}
