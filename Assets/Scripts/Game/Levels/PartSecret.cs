using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Levels
{
	public class PartSecret : MonoBehaviour
	{
		// A secret is tapped this many times, and collecting it emits this
		// many particles.
		private const int DefaultSecretTapCount = 3;
		private const int CollectParticleCount = 5;

		private void Awake()
		{
			if (GameProgress.GetBool(ProgressKeys.PartSecretFound(key), false, GameProgress.Location.Local, null))
			{
				Destroy(gameObject);
			}
		}

		private void Start()
		{
			if (gameCamera == null)
			{
				gameCamera = WPFMonoBehaviour.mainCamera;
			}
		}

		private void Update()
		{
			if (gameCamera == null)
			{
				return;
			}
			Vector3 position = Vector3.zero;
			bool pressed = false;
			for (int i = 0; i < Touch.activeTouches.Count; i++)
			{
				Touch touch = Touch.activeTouches[i];
				if (touch.phase == TouchPhase.Began)
				{
					position = touch.screenPosition;
					pressed = true;
				}
			}
			if (Mouse.current?.leftButton.wasPressedThisFrame == true)
			{
				position = InputManager.MousePosition;
				pressed = true;
			}
			if (!pressed)
			{
				return;
			}
			Ray ray = gameCamera.ScreenPointToRay(position);
			int layerMask = 1 << LayerMask.NameToLayer("Default");
			RaycastHit raycastHit;
			if (GamePhysics.Raycast(ray, out raycastHit, float.MaxValue, layerMask) && raycastHit.transform == transform)
			{
				if (onTapAnimation)
				{
					onTapAnimation.Play();
				}
				secretTapCount--;
				if (secretTapCount == 0)
				{
					SetSecret();
				}
			}
		}

		public void SetSecret()
		{
			GameProgress.SetBool(ProgressKeys.PartSecretFound(key), true, GameProgress.Location.Local);
			UnityEngine.Debug.Log(key + " set");
			Collect();
		}

		private void Collect()
		{
			if (partToUnlock != null)
			{
				CustomizationManager.UnlockPart(partToUnlock, "secret");
			}
			if (collectEffect != null)
			{
				collectEffect.Emit(CollectParticleCount);
			}
			MeshRenderer[] componentsInChildren = GetComponentsInChildren<MeshRenderer>();
			if (componentsInChildren != null && componentsInChildren.Length > 0)
			{
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].enabled = false;
				}
			}
		}

		public Camera gameCamera;

		public string key = "Secret";

		public int secretTapCount = DefaultSecretTapCount;

		public BasePart partToUnlock;

		public AnimationPlayback onTapAnimation;

		public ParticleSystem collectEffect;
	}
}
