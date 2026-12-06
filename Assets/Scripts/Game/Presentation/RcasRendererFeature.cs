using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace RiseAndSwine.Presentation
{
	// AMD FSR 1.0 RCAS sharpening as a URP renderer feature (render graph).
	// DesktopGraphicsPipeline turns it on and sets its strength from
	// GraphicsOptions; the shader is RS_DesktopPost.shader.
	//
	// It runs once per frame: on the last camera of the last base camera's stack,
	// after everything the cameras draw and before URP's final copy to the
	// screen. It reads the camera colour texture and writes a new one that
	// becomes the camera colour, so that final copy, which knows the screen's
	// orientation on every graphics API (and with MSAA), presents the sharpened
	// frame. RCAS itself only ever goes texture to texture. Drawing it straight
	// onto the screen is what once turned the frame upside down on macOS with
	// MSAA on (commit 1510c0ec).
	// The UI Toolkit panels (settings, cheats) are drawn by URP after that final
	// copy and stay unsharpened.
	public class RcasRendererFeature : ScriptableRendererFeature
	{
		// Set by DesktopGraphicsPipeline.
		public static bool Enabled;

		// FsrRcasCon(): exp2(-sharpness in stops).
		public static float Con = 1f;

		// False when the shader is missing or unsupported.
		public static bool Available { get; private set; }

		[SerializeField]
		private Shader m_shader;

		private Material m_material;

		private RcasPass m_pass;

		private static Camera s_lastBaseCamera;

		public override void Create()
		{
			RenderPipelineManager.beginContextRendering -= RcasRendererFeature.FindLastBaseCamera;
			RenderPipelineManager.beginContextRendering += RcasRendererFeature.FindLastBaseCamera;
			RcasRendererFeature.Available = false;
			if (m_shader == null || !m_shader.isSupported)
			{
				Debug.LogError("RcasRendererFeature: Hidden/RiseAndSwine/DesktopPost is missing or unsupported; RCAS is disabled.");
				return;
			}
			CoreUtils.Destroy(m_material);
			m_material = CoreUtils.CreateEngineMaterial(m_shader);
			m_pass = new RcasPass(m_material);
			RcasRendererFeature.Available = true;
		}

		public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
		{
			if (!RcasRendererFeature.Enabled || m_pass == null)
			{
				return;
			}
			ref CameraData cameraData = ref renderingData.cameraData;
			// URP sets baseCamera only while it renders an overlay camera of a
			// stack; a Base camera drawn on its own (the splash screen, the
			// cutscenes) leaves it null, and is then its own stack.
			Camera stackBase = (cameraData.baseCamera != null) ? cameraData.baseCamera : cameraData.camera;
			if (cameraData.cameraType != CameraType.Game || !cameraData.resolveFinalTarget || stackBase != RcasRendererFeature.s_lastBaseCamera)
			{
				return;
			}
			m_material.SetFloat(RcasConId, RcasRendererFeature.Con);
			renderer.EnqueuePass(m_pass);
		}

		protected override void Dispose(bool disposing)
		{
			RenderPipelineManager.beginContextRendering -= RcasRendererFeature.FindLastBaseCamera;
			RcasRendererFeature.Available = false;
			CoreUtils.Destroy(m_material);
			m_material = null;
			m_pass = null;
		}

		// The cameras URP renders in a frame are sorted by depth, and only the
		// last base camera's stack ends the frame. A second base camera would
		// otherwise sharpen the screen twice.
		private static void FindLastBaseCamera(ScriptableRenderContext context, List<Camera> cameras)
		{
			Camera last = null;
			foreach (Camera camera in cameras)
			{
				UniversalAdditionalCameraData data;
				bool isBase = !camera.TryGetComponent<UniversalAdditionalCameraData>(out data) || data.renderType == CameraRenderType.Base;
				if (isBase && camera.cameraType == CameraType.Game && (last == null || camera.depth >= last.depth))
				{
					last = camera;
				}
			}
			RcasRendererFeature.s_lastBaseCamera = last;
		}

		private static readonly int RcasConId = Shader.PropertyToID("_RS_RcasCon");

		private sealed class RcasPass : ScriptableRenderPass
		{
			public RcasPass(Material material)
			{
				m_material = material;
				renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
				// The camera colour must be a texture RCAS can read, not the screen.
				requiresIntermediateTexture = true;
				profilingSampler = new ProfilingSampler("RS RCAS");
			}

			public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
			{
				UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
				if (resourceData.isActiveTargetBackBuffer)
				{
					return;
				}
				TextureHandle source = resourceData.activeColorTexture;
				TextureDesc desc = renderGraph.GetTextureDesc(source);
				desc.name = "_RS_Sharp";
				desc.clearBuffer = false;
				desc.msaaSamples = MSAASamples.None;
				desc.depthBufferBits = DepthBits.None;
				desc.filterMode = FilterMode.Point;
				TextureHandle destination = renderGraph.CreateTexture(desc);
				using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<PassData>("RS RCAS", out PassData passData, profilingSampler))
				{
					passData.source = source;
					passData.material = m_material;
					builder.UseTexture(source, AccessFlags.Read);
					builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
					builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
					{
						Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, 0);
					});
				}
				resourceData.cameraColor = destination;
			}

			private readonly Material m_material;

			private sealed class PassData
			{
				public TextureHandle source;

				public Material material;
			}
		}
	}
}
