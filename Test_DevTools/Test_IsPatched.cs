using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using DevTools.Testing;
using HarmonyLib;
using UnityEngine.Assertions;

namespace DevTools.Tests;

[TestFixture(TestType.MainMenu)]
[TestDescription("Checks whether a method is patched by Harmony, optionally by owner and patch type.")]
internal class Test_IsPatched
{
  // Owner of the patches ScopedMethodHook applies.
  private const string HookOwner = "DevTools.TemporaryPatch";

  private static readonly MethodInfo Target = AccessTools.Method(typeof(Test_IsPatched), nameof(PatchTarget));
  private static readonly HarmonyMethod Prefix = new(AccessTools.Method(typeof(Test_IsPatched), nameof(NoOpPrefix)));

  // Expect reports every result through SendSignal. Hooking it lets a test see a failing expectation
  // without failing the test itself.
  private static readonly MethodInfo SendSignal = AccessTools.Method(typeof(Expect), nameof(Expect.SendSignal));
  private static readonly HarmonyMethod CaptureSignal =
    new(AccessTools.Method(typeof(Test_IsPatched), nameof(CaptureSignalPrefix)));

  private static Status? signalStatus;
  private static string signalContext;
  private static string signalFailure;

  [MethodImpl(MethodImplOptions.NoInlining)]
  private static int PatchTarget(int value) => value + 1;

  private static void NoOpPrefix()
  {
  }

  private static bool CaptureSignalPrefix(Status status, string context, string failureMessage)
  {
    signalStatus = status;
    signalContext = context;
    signalFailure = failureMessage;
    return false;
  }

  /// <summary>
  /// Runs one expectation with SendSignal hooked and asserts that it reported a failure from
  /// <paramref name="context"/> whose message contains <paramref name="expectedMessage"/>.
  /// </summary>
  private static void ExpectFailure(Action expectation, string context, string expectedMessage)
  {
    signalStatus = null;
    signalContext = null;
    signalFailure = null;
    using (new ScopedMethodHook(SendSignal, prefix: CaptureSignal))
    {
      expectation();
    }
    Assert.IsTrue(signalStatus == Status.Failed, $"{context} should fail, but signalled {signalStatus?.ToString() ?? "nothing"}.");
    Assert.AreEqual(context, signalContext, "Failure was signalled by the wrong expectation.");
    Assert.IsTrue(signalFailure != null && signalFailure.Contains(expectedMessage),
      $"Failure message should contain \"{expectedMessage}\", but was \"{signalFailure}\".");
  }

  [Test]
  private void Patched()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      Expect.IsPatched(Target);
      Expect.IsPatched(Target, HookOwner);
      Expect.IsPatched(Target, HookOwner, HarmonyPatchType.Prefix);
    }
  }

  [Test]
  private void NotPatchedByOtherOwnerOrType()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      Assert.IsFalse(Expect.HasPatch(Target, "other.mod", HarmonyPatchType.All, out string[] owners));
      Assert.AreEqual(1, owners.Length);
      Assert.AreEqual(HookOwner, owners[0]);
      Assert.IsFalse(Expect.HasPatch(Target, HookOwner, HarmonyPatchType.Postfix, out owners));
      Assert.AreEqual(0, owners.Length);
      Expect.IsNotPatched(Target, "other.mod");
      Expect.IsNotPatched(Target, HookOwner, HarmonyPatchType.Transpiler);
    }
  }

  [Test]
  private void NotPatchedAfterUnpatch()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
    }
    Expect.IsNotPatched(Target);
    Expect.IsNotPatched(Target, HookOwner);
  }

  [Test]
  private void NullMethod()
  {
    Assert.IsFalse(Expect.HasPatch(null, null, HarmonyPatchType.All, out string[] owners));
    Assert.AreEqual(0, owners.Length);
  }

  [Test]
  private void IsPatchedFails()
  {
    string method = $"{typeof(Test_IsPatched).FullName}.{nameof(PatchTarget)}";
    ExpectFailure(() => Expect.IsPatched(Target), nameof(Expect.IsPatched),
      $"{method} has no patch. Owners of matching patches: none");
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      ExpectFailure(() => Expect.IsPatched(Target, "other.mod"), nameof(Expect.IsPatched),
        $"{method} has no patch from 'other.mod'. Owners of matching patches: {HookOwner}");
      ExpectFailure(() => Expect.IsPatched(Target, HookOwner, HarmonyPatchType.Postfix), nameof(Expect.IsPatched),
        $"{method} has no postfix from '{HookOwner}'. Owners of matching patches: none");
    }
  }

  [Test]
  private void IsNotPatchedFails()
  {
    string method = $"{typeof(Test_IsPatched).FullName}.{nameof(PatchTarget)}";
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      ExpectFailure(() => Expect.IsNotPatched(Target), nameof(Expect.IsNotPatched),
        $"{method} has a patch. Owners of matching patches: {HookOwner}");
      ExpectFailure(() => Expect.IsNotPatched(Target, HookOwner, HarmonyPatchType.Prefix), nameof(Expect.IsNotPatched),
        $"{method} has a prefix from '{HookOwner}'.");
    }
  }

  [Test]
  private void NullMethodFails()
  {
    ExpectFailure(() => Expect.IsPatched(null), nameof(Expect.IsPatched), "Method was Null");
    ExpectFailure(() => Expect.IsNotPatched(null), nameof(Expect.IsNotPatched), "Method was Null");
  }
}
