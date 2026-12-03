using System;
using NUnit.Framework;

/// <summary>
/// The parity probe lives in the predefined Editor assembly because only that
/// assembly can see the Spine runtime and the baked renderer helper together.
/// An asmdef test cannot reference a predefined assembly, so call it through
/// reflection, as the animation converter test already does.
/// </summary>
public sealed class SpineBakeParityTests
{
	[Test]
	public void AcceptanceLimitsAreTheMaintainerLimits()
	{
		Type acceptance = Type.GetType("SpineBakeAcceptance, Assembly-CSharp-Editor");
		Assert.IsNotNull(acceptance, "SpineBakeAcceptance was not found in Assembly-CSharp-Editor");
		AssertConst(acceptance, "ScreenWidth", 2560);
		AssertConst(acceptance, "ScreenHeight", 1600);
		AssertConst(acceptance, "UiCameraOrthographicSize", 10f);
		AssertConst(acceptance, "ScreenPixelsPerUnit", 80f);
		AssertConst(acceptance, "TileScale", 2.5f);
		AssertConst(acceptance, "TilePixelsPerUnit", 200f);
		AssertConst(acceptance, "WheelPixelsPerUnit", 80f);
		AssertConst(acceptance, "WorstPixelLimit", 0.5f);
		AssertConst(acceptance, "RmsPixelLimit", 0.1f);
		AssertConst(acceptance, "ColorChannelLimit", 1f / 255f);
		AssertConst(acceptance, "DiscreteFrameRate", 60);
		AssertConst(acceptance, "E6MeanDifferenceLimit", 0.5f);
		AssertConst(acceptance, "E6OverThresholdFractionLimit", 0.005f);
	}

	[Test]
	public void PilotBakesMatchTheSpineReference()
	{
		Type parity = Type.GetType("SpineBakeParity, Assembly-CSharp-Editor");
		Assert.IsNotNull(parity, "SpineBakeParity was not found in Assembly-CSharp-Editor");
		var method = parity.GetMethod("RunAll");
		Assert.IsNotNull(method, "SpineBakeParity.RunAll");
		string error = (string)method.Invoke(null, null);
		Assert.IsNull(error, error);
	}

	[TestCase(false)]
	[TestCase(true)]
	public void CutoverBackfillsTypedReferences(bool legacyField)
	{
		Type cutover = Type.GetType("SpineBatchCutover, Assembly-CSharp-Editor", true);
		string error = (string)cutover.GetMethod("CheckReferenceBackfill").Invoke(null, new object[] { legacyField });
		Assert.IsNull(error, error);
	}

	private static void AssertConst(Type type, string name, object expected)
	{
		System.Reflection.FieldInfo field = type.GetField(name);
		Assert.IsNotNull(field, name);
		Assert.AreEqual(expected, field.GetRawConstantValue(), name);
	}
}
