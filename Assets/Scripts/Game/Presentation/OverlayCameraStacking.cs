using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RiseAndSwine.Presentation
{
	// Keeps overlay cameras that are not part of any camera stack on screen.
	//
	// With the Built-in pipeline every enabled camera drew to the screen in depth
	// order, and a camera that cleared only depth simply drew over the ones before
	// it. URP draws an Overlay camera only from a Base camera's stack. The scene
	// and prefab cameras have their stacks saved with them (UrpMigration in
	// Assets/Editor), but a camera from another scene cannot be saved into a
	// stack: a camera kept across scene loads lives on after the scene that
	// saved it. Before URP renders, each such overlay camera is added to the stack of the Base
	// camera that drew just before it under the Built-in pipeline, at the place
	// its depth gives it.
	public static class OverlayCameraStacking
	{
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Initialize()
		{
			RenderPipelineManager.beginContextRendering -= OverlayCameraStacking.Stack;
			RenderPipelineManager.beginContextRendering += OverlayCameraStacking.Stack;
		}

		private static void Stack(ScriptableRenderContext context, List<Camera> renderedCameras)
		{
			int count = Camera.allCamerasCount;
			if (OverlayCameraStacking.s_cameras.Length < count)
			{
				OverlayCameraStacking.s_cameras = new Camera[count * 2];
			}
			count = Camera.GetAllCameras(OverlayCameraStacking.s_cameras);
			for (int i = 0; i < count; i++)
			{
				Camera overlay = OverlayCameraStacking.s_cameras[i];
				UniversalAdditionalCameraData data;
				if (overlay.targetTexture != null || !overlay.TryGetComponent<UniversalAdditionalCameraData>(out data) || data.renderType != CameraRenderType.Overlay || OverlayCameraStacking.IsStacked(overlay, count))
				{
					continue;
				}
				Camera host = OverlayCameraStacking.FindHost(overlay, count);
				if (host == null)
				{
					continue;
				}
				List<Camera> stack = host.GetUniversalAdditionalCameraData().cameraStack;
				int index = 0;
				while (index < stack.Count && stack[index] != null && stack[index].depth <= overlay.depth)
				{
					index++;
				}
				stack.Insert(index, overlay);
			}
			System.Array.Clear(OverlayCameraStacking.s_cameras, 0, count);
		}

		private static bool IsStacked(Camera overlay, int count)
		{
			for (int i = 0; i < count; i++)
			{
				UniversalAdditionalCameraData data;
				if (OverlayCameraStacking.s_cameras[i].TryGetComponent<UniversalAdditionalCameraData>(out data) && data.renderType == CameraRenderType.Base && data.cameraStack != null && data.cameraStack.Contains(overlay))
				{
					return true;
				}
			}
			return false;
		}

		// The screen Base camera with the highest depth below the overlay's.
		private static Camera FindHost(Camera overlay, int count)
		{
			Camera host = null;
			for (int i = 0; i < count; i++)
			{
				Camera camera = OverlayCameraStacking.s_cameras[i];
				UniversalAdditionalCameraData data;
				bool isBase = !camera.TryGetComponent<UniversalAdditionalCameraData>(out data) || data.renderType == CameraRenderType.Base;
				if (isBase && camera.targetTexture == null && camera.depth <= overlay.depth && (host == null || camera.depth >= host.depth))
				{
					host = camera;
				}
			}
			return host;
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			OverlayCameraStacking.s_cameras = new Camera[InitialCameraCapacity];
		}

		// Grown to twice the camera count when a scene has more cameras.
		private const int InitialCameraCapacity = 8;

		private static Camera[] s_cameras = new Camera[InitialCameraCapacity];
	}
}
