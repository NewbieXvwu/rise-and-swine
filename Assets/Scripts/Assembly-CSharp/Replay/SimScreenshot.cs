using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The SimHost's picture of the current frame, rendered by the game's own
// cameras and pipeline into an image of the asked size, as
// ScreenshotCapture's offscreen mode renders it. It runs between frames,
// while the host waits for the controller: no simulation step, no clock and
// no game update runs for it, and the camera is put back exactly as it was.
//
// camera "follow": every screen camera as the player sees the frame, HUD
//   included;
// camera "level": the game camera without the HUD, zoomed out to the
//   level's camera limits;
// camera "rect": the game camera without the HUD, showing
//   [xMin, yMin, xMax, yMax].
internal static class SimScreenshot
{
	public static JObject Capture(int width, int height, string mode, JArray rect, LevelManager manager)
	{
		SimHost.Require(width > 0 && height > 0 && width <= 2048 && height <= 2048, "Screenshot size must be 1-2048 pixels on the long edge.");
		var game = Camera.main;
		SimHost.Require(game, "The level has no main camera.");
		var position = game.transform.position;
		float size = game.orthographicSize;
		var stack = game.GetUniversalAdditionalCameraData().cameraStack;
		var fullStack = stack == null ? null : new List<Camera>(stack);
		List<Camera> cameras;
		switch (mode)
		{
			case "follow":
				cameras = ScreenCameras();
				break;
			case "level":
				var limits = manager.CurrentCameraLimits;
				SimHost.Require(limits != null, "The level has no camera limits.");
				Frame(game, limits.topLeft.x, limits.topLeft.y - limits.size.y, limits.topLeft.x + limits.size.x, limits.topLeft.y, width, height);
				cameras = new List<Camera> { game };
				stack?.RemoveAll(IsHud);
				break;
			case "rect":
				SimHost.Require(rect != null && rect.Count == 4, "camera rect needs [xMin, yMin, xMax, yMax].");
				Frame(game, (float)rect[0], (float)rect[1], (float)rect[2], (float)rect[3], width, height);
				cameras = new List<Camera> { game };
				stack?.RemoveAll(IsHud);
				break;
			default:
				throw new InvalidOperationException($"Unknown screenshot camera {mode}; use follow, level or rect.");
		}
		// As ScreenshotCapture.CaptureOffscreen: the cameras draw into a target
		// with the pipeline's MSAA (URP takes a texture target's sample count
		// from the texture), which is then resolved into a plain texture.
		var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
		int samples = pipeline != null ? pipeline.msaaSampleCount : QualitySettings.antiAliasing;
		var composite = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, Mathf.Max(1, samples));
		var final = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
		Texture2D pixels = null;
		var active = RenderTexture.active;
		try
		{
			RenderTexture.active = composite;
			GL.Clear(true, true, Color.black);
			RenderTexture.active = active;
			Matrix4x4 worldToClip = Matrix4x4.identity;
			var rendered = new JArray();
			foreach (var camera in cameras)
			{
				var previous = camera.targetTexture;
				camera.targetTexture = composite;
				if (camera == game)
				{
					worldToClip = camera.projectionMatrix * camera.worldToCameraMatrix;
				}
				camera.Render();
				camera.targetTexture = previous;
				rendered.Add(camera.name);
			}
			Graphics.Blit(composite, final);
			pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
			Read(final, pixels, active);
			string method = "Camera.Render";
			if (IsBlank(pixels))
			{
				// Camera.Render drew nothing (seen in the Linux player); ask
				// the pipeline for each camera as a render request instead.
				method = "RenderPipeline.StandardRequest";
				RenderTexture.active = final;
				GL.Clear(true, true, Color.black);
				RenderTexture.active = active;
				foreach (var camera in cameras)
				{
					var request = new RenderPipeline.StandardRequest { destination = final };
					if (RenderPipeline.SupportsRenderRequest(camera, request))
					{
						RenderPipeline.SubmitRenderRequest(camera, request);
					}
				}
				Read(final, pixels, active);
			}
			string png = Convert.ToBase64String(pixels.EncodeToPNG());
			return new JObject
			{
				["width"] = width,
				["height"] = height,
				["camera"] = mode,
				// What drew the picture, for a blank or odd screenshot.
				["cameras"] = rendered,
				["method"] = method,
				["pipeline"] = pipeline != null ? pipeline.name : null,
				["graphicsDevice"] = SystemInfo.graphicsDeviceType.ToString(),
				// Clip space of the game camera: pixel x = (ndc.x + 1) / 2 * width,
				// pixel y from the top = (1 - ndc.y) / 2 * height.
				["worldToClip"] = new JArray(Enumerable.Range(0, 16).Select(i => (object)worldToClip[i / 4, i % 4]).ToArray()),
				["png"] = png,
			};
		}
		finally
		{
			// Single-use textures: a full-resolution target per screenshot
			// would otherwise stay allocated.
			RenderTexture.active = active;
			RenderTexture.ReleaseTemporary(composite);
			RenderTexture.ReleaseTemporary(final);
			if (pixels != null)
			{
				UnityEngine.Object.Destroy(pixels);
			}
			game.transform.position = position;
			game.orthographicSize = size;
			if (stack != null)
			{
				stack.Clear();
				stack.AddRange(fullStack);
			}
		}
	}

	private static void Read(RenderTexture source, Texture2D pixels, RenderTexture active)
	{
		RenderTexture.active = source;
		pixels.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0, false);
		pixels.Apply(false);
		RenderTexture.active = active;
	}

	private static bool IsBlank(Texture2D pixels)
	{
		var colors = pixels.GetPixels32();
		return colors.All(color => color.r == colors[0].r && color.g == colors[0].g && color.b == colors[0].b);
	}

	private static bool IsHud(Camera camera) => camera && camera.CompareTag("HUDCamera");

	private static void Frame(Camera camera, float xMin, float yMin, float xMax, float yMax, int width, int height)
	{
		SimHost.Require(camera.orthographic, "Only an orthographic game camera can frame a rectangle.");
		SimHost.Require(xMax > xMin && yMax > yMin, "The rectangle is empty.");
		float aspect = (float)width / height;
		var position = camera.transform.position;
		camera.transform.position = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, position.z);
		camera.orthographicSize = Mathf.Max((yMax - yMin) * 0.5f, (xMax - xMin) * 0.5f / aspect);
	}

	// The enabled Base cameras that draw to the screen, by depth; their
	// stacks draw the Overlay cameras (ScreenshotCapture.ScreenCameras).
	private static List<Camera> ScreenCameras()
	{
		var list = new List<Camera>();
		foreach (var camera in Camera.allCameras)
		{
			if (camera.targetTexture == null && (!camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) || data.renderType == CameraRenderType.Base))
			{
				list.Add(camera);
			}
		}
		var sorted = new List<Camera>(list);
		sorted.Sort((a, b) =>
		{
			int order = a.depth.CompareTo(b.depth);
			return order != 0 ? order : list.IndexOf(a).CompareTo(list.IndexOf(b));
		});
		return sorted;
	}
}
