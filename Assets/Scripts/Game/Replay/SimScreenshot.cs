using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RiseAndSwine.Replay
{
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
		// Largest width or height a screenshot may ask for.
		private const int MaxImageSize = 2048;

		// A "rect" camera takes [xMin, yMin, xMax, yMax].
		private const int RectXMinIndex = 0;

		private const int RectYMinIndex = 1;

		private const int RectXMaxIndex = 2;

		private const int RectYMaxIndex = 3;

		private const int RectComponentCount = 4;

		// Depth buffer bits of the render targets the cameras draw into.
		private const int DepthBufferBits = 24;

		// The game camera's world-to-clip matrix is reported as its 4x4 elements.
		private const int MatrixSize = 4;

		// How many visible renderers a blank screenshot's diagnostics describe.
		private const int DiagnosedRendererCount = 8;

		public static JObject Capture(int width, int height, string mode, JArray rect, LevelManager manager)
		{
			SimHost.Require(width > 0 && height > 0 && width <= MaxImageSize && height <= MaxImageSize, "Screenshot size must be 1-2048 pixels on the long edge.");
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
					Frame(game, limits.TopLeft.x, limits.TopLeft.y - limits.Size.y, limits.TopLeft.x + limits.Size.x, limits.TopLeft.y, width, height);
					cameras = new List<Camera> { game };
					stack?.RemoveAll(IsHud);
					break;
				case "rect":
					SimHost.Require(rect != null && rect.Count == RectComponentCount, "camera rect needs [xMin, yMin, xMax, yMax].");
					Frame(game, (float)rect[RectXMinIndex], (float)rect[RectYMinIndex], (float)rect[RectXMaxIndex], (float)rect[RectYMaxIndex], width, height);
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
			var composite = RenderTexture.GetTemporary(width, height, DepthBufferBits, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, Mathf.Max(1, samples));
			var final = RenderTexture.GetTemporary(width, height, DepthBufferBits, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
			Texture2D pixels = null;
			var active = RenderTexture.active;
			// The desktop sharpening pass (RCAS) is not part of the level's
			// picture, and under the sandbox's Mesa llvmpipe it turned every
			// screenshot black, its clear colour included (CI run 47268636933).
			bool rcas = RcasRendererFeature.Enabled;
			RcasRendererFeature.Enabled = false;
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
					// Camera.Render left the picture blank; ask the pipeline for
					// each camera as a render request instead.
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
				// A blank picture says why: what a clear, the game camera and a
				// plain camera leave in a texture, and what the camera could see.
				JObject diagnostics = IsBlank(pixels) ? Diagnose(game, cameras, width, height, active) : null;
				string png = Convert.ToBase64String(pixels.EncodeToPNG());
				return new JObject
				{
					["width"] = width,
					["height"] = height,
					["camera"] = mode,
					// What drew the picture, for a blank or odd screenshot.
					["cameras"] = rendered,
					["method"] = method,
					["diagnostics"] = diagnostics,
					["sharpeningSkipped"] = rcas,
					["pipeline"] = pipeline != null ? pipeline.name : null,
					["graphicsDevice"] = SystemInfo.graphicsDeviceType.ToString(),
					// Clip space of the game camera: pixel x = (ndc.x + 1) / 2 * width,
					// pixel y from the top = (1 - ndc.y) / 2 * height.
					["worldToClip"] = new JArray(Enumerable.Range(0, MatrixSize * MatrixSize).Select(i => (object)worldToClip[i / MatrixSize, i % MatrixSize]).ToArray()),
					["png"] = png,
				};
			}
			finally
			{
				// Single-use textures: a full-resolution target per screenshot
				// would otherwise stay allocated.
				RcasRendererFeature.Enabled = rcas;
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

		private static JObject Diagnose(Camera game, List<Camera> cameras, int width, int height, RenderTexture active)
		{
			var result = new JObject
			{
				["pipelineInstance"] = RenderPipelineManager.currentPipeline?.GetType().Name,
				["renderFrameInterval"] = OnDemandRendering.renderFrameInterval,
				["frameCount"] = Time.frameCount,
				["rcasAvailable"] = RcasRendererFeature.Available,
			};
			var probe = RenderTexture.GetTemporary(width, height, DepthBufferBits, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
			var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
			var plain = new GameObject("SimHost probe camera").AddComponent<Camera>();
			try
			{
				RenderTexture.active = probe;
				GL.Clear(true, true, Color.magenta);
				RenderTexture.active = active;
				Read(probe, texture, active);
				result["afterClear"] = Pixel(texture);
				var previous = game.targetTexture;
				game.targetTexture = probe;
				game.Render();
				game.targetTexture = previous;
				Read(probe, texture, active);
				result["afterGameCamera"] = Pixel(texture);
				result["gameCameraUniform"] = IsBlank(texture);
				plain.CopyFrom(game);
				plain.clearFlags = CameraClearFlags.SolidColor;
				plain.backgroundColor = Color.green;
				plain.cullingMask = ~0;
				plain.targetTexture = probe;
				plain.Render();
				Read(probe, texture, active);
				result["afterPlainCamera"] = Pixel(texture);
				result["plainCameraUniform"] = IsBlank(texture);
				// The same without MSAA.
				if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset)
				{
					int samples = asset.msaaSampleCount;
					asset.msaaSampleCount = 1;
					try
					{
						plain.Render();
					}
					finally
					{
						asset.msaaSampleCount = samples;
					}
					Read(probe, texture, active);
					result["afterPlainCameraNoMsaa"] = Pixel(texture);
				}
			}
			catch (Exception e)
			{
				result["error"] = e.ToString();
			}
			finally
			{
				plain.targetTexture = null;
				UnityEngine.Object.DestroyImmediate(plain.gameObject);
				RenderTexture.ReleaseTemporary(probe);
				UnityEngine.Object.Destroy(texture);
			}
			result["cameras"] = new JArray(cameras.Select(camera =>
			{
				camera.TryGetComponent<UniversalAdditionalCameraData>(out var data);
				return new JObject
				{
					["name"] = camera.name,
					["enabled"] = camera.enabled,
					["cullingMask"] = camera.cullingMask,
					["clearFlags"] = camera.clearFlags.ToString(),
					["background"] = ColorUtility.ToHtmlStringRGBA(camera.backgroundColor),
					["near"] = camera.nearClipPlane,
					["far"] = camera.farClipPlane,
					["rect"] = camera.rect.ToString(),
					["renderType"] = data ? data.renderType.ToString() : null,
					["stack"] = data && data.cameraStack != null ? data.cameraStack.Count : 0,
				};
			}));
			var planes = GeometryUtility.CalculateFrustumPlanes(game);
			var renderers = UnityEngine.Object.FindObjectsByType<Renderer>();
			var visible = renderers.Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy &&
				GeometryUtility.TestPlanesAABB(planes, renderer.bounds)).ToList();
			result["renderers"] = renderers.Length;
			result["inFrustum"] = visible.Count;
			result["inCullingMask"] = visible.Count(renderer => (game.cullingMask & (1 << renderer.gameObject.layer)) != 0);
			result["samples"] = new JArray(visible.Take(DiagnosedRendererCount).Select(renderer => new JObject
			{
				["name"] = renderer.name,
				["type"] = renderer.GetType().Name,
				["layer"] = renderer.gameObject.layer,
				["shader"] = renderer.sharedMaterial ? renderer.sharedMaterial.shader.name : null,
				["supported"] = renderer.sharedMaterial && renderer.sharedMaterial.shader.isSupported,
				["texture"] = renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : null,
				["z"] = renderer.bounds.center.z,
			}));
			return result;
		}

		private static string Pixel(Texture2D texture) =>
			ColorUtility.ToHtmlStringRGB(texture.GetPixel(texture.width / 2, texture.height / 2));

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
}
