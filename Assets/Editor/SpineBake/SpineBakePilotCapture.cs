using System;
using System.Globalization;
using System.IO;
using RiseAndSwine.Modding;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using GameSprite = global::Sprite;

/// <summary>
/// Renders the pilot scene with the original Spine objects and with the baked
/// objects at the same camera and clock. The two image folders are compared
/// with tools/screenshots/compare.py.
/// </summary>
public static class SpineBakePilotCapture
{
	private const string ScenePath = "Assets/SpineBaked/Pilot/SpineBakePilot.unity";

	private const int Width = 1920;

	private const int Height = 1080;

	[MenuItem("Tools/Rise and Swine/Spine Bake/Capture Pilot E6")]
	public static void CaptureMenu()
	{
		Debug.Log(Capture(Path.GetFullPath("Builds/spine-bake-pilot")));
	}

	public static string Capture(string outputRoot)
	{
		Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
		GameObject original = FindRoot(scene, "Original");
		GameObject baked = FindRoot(scene, "Baked");
		Camera camera = Object.FindAnyObjectByType<Camera>();
		if (original == null || baked == null || camera == null)
		{
			throw new InvalidOperationException("The pilot scene is missing Original, Baked or the camera.");
		}
		string before = Path.Combine(outputRoot, "before");
		string after = Path.Combine(outputRoot, "after");
		Directory.CreateDirectory(before);
		Directory.CreateDirectory(after);
		Scene menu = default(Scene);
		GameObject originalWheel = null;
		var report = new System.Text.StringBuilder();
		try
		{
			// The pilot does not ship a second copy of the original wheel.
			// Pull it out of MainMenu for the comparison only, then close the
			// menu scene without saving.
			menu = EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/MainMenu.unity", OpenSceneMode.Additive);
			GameObject source = SpineBakePilot.FindWheelSource(menu);
			if (source == null)
			{
				throw new InvalidOperationException("The loot wheel popup was not found in MainMenu.");
			}
			originalWheel = Object.Instantiate(source);
			originalWheel.name = "Wheel";
			SceneManager.MoveGameObjectToScene(originalWheel, scene);
			originalWheel.transform.SetParent(original.transform, false);
			originalWheel.transform.localPosition = new Vector3(0f, -12f, 0f);
			// Close the source scene now. The copy lives in the pilot scene;
			// keeping MainMenu open would draw its real UI over the capture.
			EditorSceneManager.CloseScene(menu, true);
			menu = default(Scene);
			CaptureTile(original, baked, camera, before, after, report);
			CaptureWheel(original, baked, camera, before, after, report);
		}
		finally
		{
			if (originalWheel != null)
			{
				Object.DestroyImmediate(originalWheel);
			}
			if (menu.IsValid())
			{
				EditorSceneManager.CloseScene(menu, true);
			}
			if (scene.IsValid())
			{
				EditorSceneManager.CloseScene(scene, true);
			}
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		}
		return report.ToString();
	}

	private static void CaptureTile(GameObject original, GameObject baked, Camera camera, string before, string after, System.Text.StringBuilder report)
	{
		Transform originalTile = original.transform.Find("Tile");
		Transform bakedTile = baked.transform.Find("Tile");
		Transform originalWheel = original.transform.Find("Wheel");
		Transform bakedWheel = baked.transform.Find("Wheel");
		Transform originalAnimationRoot = originalTile.Find("EpisodeAnimation");
		Transform bakedAnimationRoot = bakedTile.Find("ElPorkado_Baked");
		SkeletonAnimation originalAnimation = originalAnimationRoot.GetComponent<SkeletonAnimation>();
		AnimationPlayback bakedPlayback = bakedAnimationRoot.GetComponent<AnimationPlayback>();
		if (originalAnimation == null || bakedPlayback == null)
		{
			throw new InvalidOperationException("The pilot tile is missing its animation components.");
		}
		AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/SpineBaked/ElPorkado/Clips/ElPorkado_Idle.anim");
		PrepareOriginal(originalAnimation);
		bakedPlayback.AddClip(idle, "ElPorkado_Idle", PlaybackWrapMode.Loop);
		bakedPlayback.Play("ElPorkado_Idle");
		WarmUp(bakedPlayback, "ElPorkado_Idle");
		RebuildSprites(original);
		RebuildSprites(baked);
		Frame(camera, originalAnimationRoot);
		foreach (float time in new[] { 0f, 0.5f, 7.6666f })
		{
			originalTile.gameObject.SetActive(true);
			bakedTile.gameObject.SetActive(false);
			originalWheel.gameObject.SetActive(false);
			bakedWheel.gameObject.SetActive(false);
			SetOriginalTime(originalAnimation, "ElPorkado_Idle", true, time);
			SetBakedTime(bakedPlayback, "ElPorkado_Idle", time);
			Render(camera, Path.Combine(before, "tile_" + FileName(time) + ".png"));
			originalTile.gameObject.SetActive(false);
			bakedTile.gameObject.SetActive(true);
			SetBakedTime(bakedPlayback, "ElPorkado_Idle", time);
			Render(camera, Path.Combine(after, "tile_" + FileName(time) + ".png"));
			report.AppendLine("tile " + time.ToString("R", CultureInfo.InvariantCulture));
		}
		originalTile.gameObject.SetActive(true);
		bakedTile.gameObject.SetActive(false);
	}

	private static void CaptureWheel(GameObject original, GameObject baked, Camera camera, string before, string after, System.Text.StringBuilder report)
	{
		Transform originalTile = original.transform.Find("Tile");
		Transform bakedTile = baked.transform.Find("Tile");
		Transform originalWheel = original.transform.Find("Wheel");
		Transform bakedWheel = baked.transform.Find("Wheel");
		SkeletonAnimation originalAnimation = originalWheel.GetComponent<SkeletonAnimation>();
		AnimationPlayback bakedPlayback = bakedWheel.GetComponent<AnimationPlayback>();
		if (originalAnimation == null || bakedPlayback == null)
		{
			throw new InvalidOperationException("The pilot wheel is missing its animation components.");
		}
		AnimationClip popUp = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/SpineBaked/Wheel_Parent/Clips/PopUp.anim");
		AnimationClip shake = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/SpineBaked/Wheel_Parent/Clips/Shake.anim");
		PrepareOriginal(originalAnimation);
		bakedPlayback.AddClip(popUp, "PopUp", PlaybackWrapMode.Once);
		bakedPlayback.AddClip(shake, "Shake", PlaybackWrapMode.Once);
		WarmUp(bakedPlayback, "PopUp");
		WarmUp(bakedPlayback, "Shake");
		RebuildSprites(original);
		RebuildSprites(baked);
		NormalizeButton(originalWheel, "SpinAgain");
		NormalizeButton(bakedWheel, "SpinAgain");
		NormalizeButton(originalWheel, "DoneButton");
		NormalizeButton(bakedWheel, "DoneButton");
		Transform wheelPanel = originalWheel.Find("SkeletonUtility-Root/root/BN_Shake/LootWheel");
		Frame(camera, wheelPanel != null ? wheelPanel : originalWheel);
		foreach (string animation in new[] { "PopUp", "Shake" })
		{
			float[] times = animation == "PopUp" ? new[] { 0f, 0.1666f, 0.4666f } : new[] { 0.0666f, 0.1f };
			foreach (float time in times)
			{
				originalTile.gameObject.SetActive(false);
				bakedTile.gameObject.SetActive(false);
				originalWheel.gameObject.SetActive(true);
				bakedWheel.gameObject.SetActive(false);
				SetOriginalTime(originalAnimation, animation, false, time);
				Render(camera, Path.Combine(before, "wheel_" + animation + "_" + FileName(time) + ".png"));
				originalWheel.gameObject.SetActive(false);
				bakedWheel.gameObject.SetActive(true);
				SetBakedTime(bakedPlayback, animation, time);
				Render(camera, Path.Combine(after, "wheel_" + animation + "_" + FileName(time) + ".png"));
				report.AppendLine("wheel " + animation + " " + time.ToString("R", CultureInfo.InvariantCulture));
			}
		}
		originalTile.gameObject.SetActive(true);
		bakedTile.gameObject.SetActive(false);
		originalWheel.gameObject.SetActive(true);
		bakedWheel.gameObject.SetActive(false);
	}

	private static void PrepareOriginal(SkeletonAnimation animation)
	{
		animation.Initialize(true);
		animation.timeScale = 0f;
		animation.enabled = false;
	}

	private static void SetOriginalTime(SkeletonAnimation animation, string name, bool loop, float time)
	{
		animation.state.ClearTracks();
		animation.state.SetAnimation(0, name, loop);
		animation.state.GetCurrent(0).Time = time;
		animation.Update(0f);
		animation.Update(0f);
		animation.LateUpdate();
		foreach (SkeletonUtilityBone bone in animation.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			bone.DoUpdate();
		}
	}

	private static void SetBakedTime(AnimationPlayback playback, string name, float time)
	{
		playback.Play(name);
		playback[name].Time = time;
		playback.Sample();
		playback.Sample();
		foreach (SpineBakedRenderer renderer in playback.GetComponentsInChildren<SpineBakedRenderer>(true))
		{
			renderer.Apply();
		}
	}

	private static void WarmUp(AnimationPlayback playback, string name)
	{
		playback[name].Time = 0f;
		playback.Sample();
		playback.Sample();
	}

	private static void NormalizeButton(Transform wheel, string name)
	{
		Transform button = wheel.Find("SkeletonUtility-Root/root/BN_Shake/" + name);
		if (button == null)
		{
			return;
		}
		Transform enabled = button.Find("Enabled");
		Transform disabled = button.Find("Disabled");
		if (enabled != null)
		{
			enabled.gameObject.SetActive(true);
		}
		if (disabled != null)
		{
			disabled.gameObject.SetActive(false);
		}
	}

	private static void RebuildSprites(GameObject root)
	{
		foreach (GameSprite sprite in root.GetComponentsInChildren<GameSprite>(true))
		{
			MeshFilter filter = sprite.GetComponent<MeshFilter>();
			if (filter == null || filter.sharedMesh != null)
			{
				continue;
			}
			sprite.RebuildMesh();
		}
	}

	private static void Frame(Camera camera, Transform target)
	{
		Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
		bool hasBounds = false;
		Bounds bounds = default(Bounds);
		foreach (Renderer renderer in renderers)
		{
			if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
			{
				continue;
			}
			if (!hasBounds)
			{
				bounds = renderer.bounds;
				hasBounds = true;
			}
			else
			{
				bounds.Encapsulate(renderer.bounds);
			}
		}
		if (!hasBounds)
		{
			camera.transform.position = new Vector3(0f, 0f, -10f);
			camera.orthographic = true;
			camera.orthographicSize = 5f;
			return;
		}
		float aspect = (float)Width / Height;
		float size = Mathf.Max(bounds.extents.y, bounds.extents.x / aspect) * 1.15f + 0.1f;
		camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, -10f);
		camera.orthographic = true;
		camera.orthographicSize = Mathf.Max(0.5f, size);
	}

	private static void Toggle(GameObject root, bool active)
	{
		root.SetActive(active);
	}

	private static void Render(Camera camera, string path)
	{
		var texture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
		RenderTexture previous = RenderTexture.active;
		try
		{
			camera.targetTexture = texture;
			camera.Render();
			RenderTexture.active = texture;
			var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
			image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
			image.Apply();
			File.WriteAllBytes(path, image.EncodeToPNG());
			Object.DestroyImmediate(image);
		}
		finally
		{
			camera.targetTexture = null;
			RenderTexture.active = previous;
			Object.DestroyImmediate(texture);
		}
	}

	private static string FileName(float time)
	{
		return time.ToString("0.0000", CultureInfo.InvariantCulture).Replace('.', '_');
	}

	private static GameObject FindRoot(Scene scene, string name)
	{
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			if (root.name == name)
			{
				return root;
			}
		}
		return null;
	}
}
