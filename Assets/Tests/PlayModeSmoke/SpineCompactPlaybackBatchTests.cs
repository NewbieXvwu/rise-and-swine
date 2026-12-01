using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SpineCompactPlaybackBatchTests
{
	private static readonly Type ClipType = Type.GetType("SpineCompactClipData, Assembly-CSharp", true);
	private static readonly Type FormatType = Type.GetType("SpineCompactFormat, Assembly-CSharp", true);
	private static readonly Type PlaybackType = Type.GetType("SpineCompactPlayback, Assembly-CSharp", true);
	private static readonly Type BakedType = Type.GetType("SpineBakedRenderer, Assembly-CSharp", true);

	private static object Clip(string name, float duration, bool loop)
	{
		object clip = Activator.CreateInstance(ClipType);
		ClipType.GetField("Name").SetValue(clip, name);
		ClipType.GetField("Duration").SetValue(clip, duration);
		ClipType.GetField("Loop").SetValue(clip, loop);
		SetEmptyArray(clip, "Setup");
		SetEmptyArray(clip, "Bones");
		SetEmptyArray(clip, "Ears");
		SetEmptyArray(clip, "Followers");
		SetEmptyArray(clip, "Slots");
		SetEmptyArray(clip, "Colors");
		SetEmptyArray(clip, "FollowerSetup");
		SetEmptyArray(clip, "CurveCatalog");
		SetEmptyArray(clip, "Geometry");
		SetEmptyArray(clip, "Events");
		return clip;
	}

	private static void SetEmptyArray(object clip, string fieldName)
	{
		FieldInfo field;
		switch (fieldName)
		{
			case "Setup": field = ClipType.GetField("Setup"); break;
			case "Bones": field = ClipType.GetField("Bones"); break;
			case "Ears": field = ClipType.GetField("Ears"); break;
			case "Followers": field = ClipType.GetField("Followers"); break;
			case "Slots": field = ClipType.GetField("Slots"); break;
			case "Colors": field = ClipType.GetField("Colors"); break;
			case "FollowerSetup": field = ClipType.GetField("FollowerSetup"); break;
			case "CurveCatalog": field = ClipType.GetField("CurveCatalog"); break;
			case "Geometry": field = ClipType.GetField("Geometry"); break;
			case "Events": field = ClipType.GetField("Events"); break;
			default: throw new InvalidOperationException(fieldName);
		}
		field.SetValue(clip, Array.CreateInstance(field.FieldType.GetElementType(), 0));
	}

	private static Component Player(GameObject owner, params object[] clips)
	{
		Array array = Array.CreateInstance(ClipType, clips.Length);
		for (int i = 0; i < clips.Length; i++) array.SetValue(clips[i], i);
		byte[] data = (byte[])FormatType.GetMethod("Pack", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { array });
		Component playback = owner.AddComponent(PlaybackType);
		PlaybackType.GetMethod("Configure", new[] { typeof(byte[]), typeof(string), typeof(bool) }).Invoke(playback, new object[] { data, (string)ClipType.GetField("Name").GetValue(clips[0]), false });
		return playback;
	}

	private static void Call(Component playback, string method, params object[] args)
	{
		MethodInfo target;
		switch (method)
		{
			case "SetTimeSource": target = PlaybackType.GetMethod("SetTimeSource"); break;
			case "PlayClip": target = PlaybackType.GetMethod("PlayClip"); break;
			case "Tick": target = PlaybackType.GetMethod("Tick"); break;
			case "SetVisible": target = PlaybackType.GetMethod("SetVisible"); break;
			default: throw new InvalidOperationException(method);
		}
		target.Invoke(playback, args);
	}

	private static float TimeOf(Component playback) => (float)PlaybackType.GetProperty("ClipTime").GetValue(playback);

	[UnityTest]
	public IEnumerator RealtimeSourceAdvancesWithTimeScaleZero()
	{
		float previous = Time.timeScale;
		var owner = new GameObject("RealtimePlayer");
		try
		{
			Component playback = Player(owner, Clip("Idle", 2f, true));
			Type sourceType = PlaybackType.GetNestedType("TimeSource");
			object realtime = Enum.Parse(sourceType, "RealTime");
			Call(playback, "SetTimeSource", realtime);
			Call(playback, "PlayClip", "Idle", true, true, -1f);
			Type gameTimeType = Type.GetType("GameTime, Assembly-CSharp", true);
			gameTimeType.GetField("m_realTimeDelta", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0.05f);
			Time.timeScale = 0f;
			yield return null;
			Assert.That(TimeOf(playback), Is.GreaterThan(0f));
		}
		finally
		{
			Time.timeScale = previous;
			UnityEngine.Object.Destroy(owner);
		}
	}

	[Test]
	public void CompleteThenEndMatchesSpineOrder()
	{
		var owner = new GameObject("OrderPlayer");
		try
		{
			Component playback = Player(owner, Clip("Once", 0.1f, false), Clip("Next", 0.1f, false));
			var order = new List<string>();
			EventInfo completed = PlaybackType.GetEvent("Completed");
			EventInfo ended = PlaybackType.GetEvent("Ended");
			Action<string> onComplete = _ => order.Add("complete");
			Action<string> onEnd = _ => order.Add("end");
			completed.AddEventHandler(playback, onComplete);
			ended.AddEventHandler(playback, onEnd);
			Call(playback, "PlayClip", "Once", false, true, -1f);
			Call(playback, "Tick", 0.2f);
			Assert.That(order, Is.EqualTo(new[] { "complete" }));
			Call(playback, "Tick", 0f);
			Assert.That(order, Is.EqualTo(new[] { "complete", "end" }));
			completed.RemoveEventHandler(playback, onComplete);
			ended.RemoveEventHandler(playback, onEnd);
		}
		finally
		{
			UnityEngine.Object.Destroy(owner);
		}
	}

	[Test]
	public void ReplacingAnEntryFiresEndImmediately()
	{
		var owner = new GameObject("ReplacePlayer");
		try
		{
			Component playback = Player(owner, Clip("One", 1f, false), Clip("Two", 1f, false));
			var ended = new List<string>();
			Action<string> onEnd = ended.Add;
			PlaybackType.GetEvent("Ended").AddEventHandler(playback, onEnd);
			Call(playback, "PlayClip", "One", false, true, -1f);
			Call(playback, "PlayClip", "Two", false, true, -1f);
			Assert.That(ended, Is.EqualTo(new[] { "One" }));
			PlaybackType.GetEvent("Ended").RemoveEventHandler(playback, onEnd);
		}
		finally
		{
			UnityEngine.Object.Destroy(owner);
		}
	}

	[Test]
	public void NestedPlayerIsOutsideParentVisibility()
	{
		var parent = new GameObject("ParentPlayer");
		var child = new GameObject("NestedPlayer");
		try
		{
			child.transform.SetParent(parent.transform, false);
			var childRendererObject = new GameObject("NestedRenderer");
			childRendererObject.transform.SetParent(child.transform, false);
			childRendererObject.AddComponent<MeshFilter>();
			MeshRenderer childRenderer = childRendererObject.AddComponent<MeshRenderer>();
			Component baked = childRendererObject.AddComponent(BakedType);
			BakedType.GetField("SetupEnabled").SetValue(baked, true);
			Component childPlayback = Player(child, Clip("Child", 1f, true));
			Call(childPlayback, "PlayClip", "Child", true, true, -1f);
			Component parentPlayback = Player(parent, Clip("Parent", 1f, true));
			Call(parentPlayback, "PlayClip", "Parent", true, true, -1f);
			Call(parentPlayback, "SetVisible", false);
			Assert.That(childRenderer.enabled, Is.True);
		}
		finally
		{
			UnityEngine.Object.Destroy(parent);
		}
	}
}
