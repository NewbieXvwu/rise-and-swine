using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>The base of collectables that are taken once, such as star boxes, part boxes and desserts; ResetToStartPosition puts one back where it started.</summary>
	public abstract class OneTimeCollectable : WPFMonoBehaviour
	{
		// A part of the same contraption this close to the collecting part also counts.
		private const float CollectRadius = 2.5f;

		public bool Disabled
		{
			get
			{
				return disabled;
			}
		}

		public Vector3 StartPosition
		{
			get
			{
				return startPosition;
			}
		}

		public string NameKey
		{
			get
			{
				if (string.IsNullOrEmpty(cachedNameKey))
				{
					cachedNameKey = GetNameKey();
				}
				return cachedNameKey;
			}
		}

		protected virtual void Start()
		{
			startPosition = transform.position;
			startPositionInited = true;
			isDynamic = (GetComponent<LevelRigidbody>() != null);
			isBox = (this is PartBox || this is StarBox);
			if (isBox)
			{
				CheckIfGhost();
			}
			components = GetComponents<Component>();
			EventManager.Connect<UIEvent>(this, new EventManager.OnEvent<UIEvent>(OnUIEvent));
			EventManager.Connect<GameStateChanged>(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		protected virtual void OnDestroy()
		{
			EventManager.Disconnect<UIEvent>(new EventManager.OnEvent<UIEvent>(OnUIEvent));
			EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public void ResetToStartPosition()
		{
			if (startPositionInited && !collected)
			{
				transform.position = startPosition;
			}
		}

		private void OnTriggerEnter(Collider col)
		{
			if (disabled || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				return;
			}
			BasePart basePart = FindPart(col);
			if (basePart && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ContraptionRunning)
			{
				WPFMonoBehaviour.levelManager.ContraptionRunning.FinishConnectedComponentSearch();
				BasePart basePart2 = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPig();
				if (WPFMonoBehaviour.levelManager.ContraptionRunning.IsConnectedToPig(basePart, col))
				{
					Collect();
				}
				else if (basePart.Id == PartIds.GoldenPig)
				{
					Collect();
				}
				else
				{
					List<BasePart> parts = WPFMonoBehaviour.levelManager.ContraptionRunning.Parts;
					for (int i = 0; i < parts.Count; i++)
					{
						BasePart basePart3 = parts[i];
						if (basePart3 != null && basePart3.ConnectedComponent == basePart.ConnectedComponent && Vector3.Distance(basePart3.transform.position, basePart2.transform.position) < CollectRadius)
						{
							Collect();
							break;
						}
					}
				}
			}
		}

		private BasePart FindPart(Collider collider)
		{
			Transform transform = collider.transform;
			while (transform != null)
			{
				BasePart component = transform.GetComponent<BasePart>();
				if (component)
				{
					return component;
				}
				transform = transform.parent;
			}
			return null;
		}

		protected virtual void DisableGoal(bool disable = true)
		{
			HideChildren(transform, disable);
			disabled = disable;
			collected = disable;
			for (int i = 0; i < components.Length; i++)
			{
				if (components[i] is MonoBehaviour)
				{
					(components[i] as MonoBehaviour).enabled = !disable;
				}
				else if (components[i] is Renderer)
				{
					(components[i] as Renderer).enabled = !disable;
				}
				else if (components[i] is Collider)
				{
					(components[i] as Collider).enabled = !disable;
				}
				else if (components[i] is Rigidbody)
				{
					UnityEngine.Debug.LogWarning("DisableGoal for " + transform.name + ", isKinematic will be " + (!isDynamic || disable).ToString());
					(components[i] as Rigidbody).isKinematic = (!isDynamic || disable);
					(components[i] as Rigidbody).detectCollisions = !disable;
				}
			}
		}

		public virtual bool IsDisabled()
		{
			return disabled;
		}

		private void HideChildren(Transform parent, bool hide = true)
		{
			for (int i = 0; i < parent.childCount; i++)
			{
				Transform child = parent.GetChild(i);
				Renderer component = child.GetComponent<Renderer>();
				if (component != null)
				{
					component.enabled = !hide;
				}
				child.gameObject.SetActive(!hide);
				HideChildren(child, hide);
			}
		}

		public virtual void Collect()
		{
			if (collected)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, transform.rotation);
			}
			AudioManager instance = Singleton<AudioManager>.Instance;
			instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
			collected = true;
			DisableGoal(true);
			EventManager.Send<ObjectiveAchieved>(default(ObjectiveAchieved));
			OnCollected();
		}

		public virtual void OnCollected()
		{
		}

		protected virtual void OnUIEvent(UIEvent data)
		{
			if (!isBox)
			{
				return;
			}
			if (disabled && data.type == UIEvent.Type.Building)
			{
				CheckIfGhost();
				if (CachedRigidbody != null)
				{
					CachedRigidbody.isKinematic = true;
				}
			}
			if (!disabled && isDynamic && data.type == UIEvent.Type.Play)
			{
				CachedRigidbody.isKinematic = false;
			}
		}

		protected virtual void OnGameStateChanged(GameStateChanged data)
		{
			if (data.state == LevelManager.GameState.Building)
			{
				ResetToStartPosition();
			}
		}

		private void CheckIfGhost()
		{
			if (this is StarBox || this is PartBox)
			{
				if (!string.IsNullOrEmpty(NameKey))
				{
					isGhost = GameProgress.HasSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, NameKey);
				}
				if (isGhost && this is StarBox)
				{
					MakeGhostBox();
				}
				else if (isGhost && this is PartBox)
				{
					MakeGhostBox();
				}
				return;
			}
		}

		private void MakeGhostBox()
		{
			MeshRenderer component = GetComponent<MeshRenderer>();
			if (component == null)
			{
				return;
			}
			int index = (!component.sharedMaterial.name.StartsWith("IngameAtlas2")) ? 0 : 1;
			component.sharedMaterial = AtlasMaterials.Instance.DimmedRenderQueueMaterials[index];
			Transform transform = base.transform.Find("Glow");
			if (transform != null)
			{
				transform.gameObject.SetActive(false);
			}
			if (disabled)
			{
				DisableGoal(false);
			}
		}

		protected void ShowXPParticles()
		{
			if (xpParticles)
			{
				Instantiate<GameObject>(xpParticles, transform.position, transform.rotation);
			}
		}

		protected abstract string GetNameKey();

		[SerializeField]
		protected ParticleSystem collectedEffect;

		[SerializeField]
		private GameObject xpParticles;

		public bool collected;

		private Vector3 startPosition = Vector3.zero;

		private bool startPositionInited;

		protected bool disabled;

		protected bool isDynamic;

		protected bool isBox;

		protected bool isGhost;

		protected Component[] components;

		private string cachedNameKey = string.Empty;
	}
}
