using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Levels
{
	public class DecorationBalloon : WPFMonoBehaviour
	{
		private void Start()
		{
			m_rope = gameObject.AddComponent<RopeVisualization>();
			m_rope.m_stringMaterial = m_stringMaterial;
			m_rope.m_pos1Anchor = Vector3.down * 0.5f + 1.1f * Vector3.forward;
			if (m_anchor == null)
			{
				m_anchor = new GameObject("Anchor")
				{
					transform =
					{
						parent = transform,
						localPosition = Vector3.down * 2.5f
					}
				}.transform;
			}
			m_rope.m_pos2Transform = m_anchor;
			Vector3 pos2Anchor = m_anchor.transform.InverseTransformPoint(transform.position);
			pos2Anchor.y = 0f;
			m_rope.m_pos2Anchor = pos2Anchor;
		}

		private void Update()
		{
			if (WPFMonoBehaviour.mainCamera == null)
			{
				return;
			}
			Vector3 position = Vector3.zero;
			bool touchBegan = false;
			for (int i = 0; i < Touch.activeTouches.Count; i++)
			{
				Touch touch = Touch.activeTouches[i];
				if (touch.phase == TouchPhase.Began)
				{
					position = touch.screenPosition;
					touchBegan = true;
				}
			}
			if (!touchBegan)
			{
				return;
			}
			Ray ray = WPFMonoBehaviour.mainCamera.ScreenPointToRay(position);
			int layerMask = 1 << LayerMask.NameToLayer("Default");
			RaycastHit raycastHit;
			if (GamePhysics.Raycast(ray, out raycastHit, 3.40282347E+38f, layerMask) && raycastHit.transform == transform)
			{
				Pop();
			}
		}

		[ContextMenu("Pop")]
		public void Pop()
		{
			AudioSource balloonPop = WPFMonoBehaviour.gameData.commonAudioCollection.balloonPop;
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(balloonPop, WPFMonoBehaviour.hudCamera.transform);
			ParticleSystem component = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_ballonParticles).GetComponent<ParticleSystem>();
			component.transform.position = transform.position;
			LayerHelper.SetLayer(component.gameObject, gameObject.layer, true);
			component.Play();
			Destroy(gameObject);
		}

		[SerializeField]
		protected Material m_stringMaterial;

		[SerializeField]
		protected Transform m_anchor;

		protected RopeVisualization m_rope;
	}
}
