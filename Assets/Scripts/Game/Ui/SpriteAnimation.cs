using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(Sprite))]
	public class SpriteAnimation : MonoBehaviour
	{
		private void OnEnable()
		{
			if (m_autoPlay && !string.IsNullOrEmpty(m_autoPlayName))
			{
				Play(m_autoPlayName);
			}
		}

		public List<Animation> GetAnimations()
		{
			return m_animations;
		}

		public Animation GetAnimation(string name)
		{
			for (int index = 0; index < m_animations.Count; index++)
			{
				if (m_animations[index].Name == name)
				{
					return m_animations[index];
				}
			}
			return null;
		}

		public void CopyFrom(SpriteAnimation source)
		{
			m_animations = new List<Animation>(source.m_animations);
			m_childAnimations = new List<SpriteAnimation>(source.m_childAnimations);
			InitializeAnimations(Singleton<RuntimeSpriteDatabase>.Instance);
		}

		public void Play(string name)
		{
			if (!m_initialized)
			{
				InitializeAnimations(Singleton<RuntimeSpriteDatabase>.Instance);
			}
			m_nextAnimation = null;
			for (int index = 0; index < m_animations.Count; index++)
			{
				if (m_animations[index].Name == name)
				{
					m_nextAnimation = m_animations[index];
					break;
				}
			}
			if (m_nextAnimation == null && m_animations.Count > 0)
			{
				m_nextAnimation = m_animations[0];
			}
			if (m_currentAnimation == null && m_nextAnimation != null)
			{
				PlayImmediately(m_nextAnimation);
			}
		}

		private void PlayImmediately(Animation animation)
		{
			if (!m_initialized)
			{
				InitializeAnimations(Singleton<RuntimeSpriteDatabase>.Instance);
			}
			m_currentAnimation = animation;
			m_nextAnimation = null;
			m_timer = 0f;
			m_frame = 0;
			m_meshFilter.sharedMesh = m_currentAnimation.Frames[m_frame].Mesh;
			for (int index = 0; index < m_childAnimations.Count; index++)
			{
				m_childAnimations[index].PlayImmediately(animation.Name);
			}
			if (PlayCallback != null)
			{
				PlayCallback(animation.Name);
			}
		}

		private void PlayImmediately(string name)
		{
			m_currentAnimation = null;
			Play(name);
		}

		public List<Animation> Animations
		{
			get
			{
				return m_animations;
			}
			set
			{
				m_animations = value;
			}
		}

		public void InitializeAnimations(RuntimeSpriteDatabase db)
		{
			m_timer = 0f;
			m_frame = 0;
			m_sprite = GetComponent<global::RiseAndSwine.Ui.Sprite>();
			m_meshFilter = GetComponent<MeshFilter>();
			string id = m_sprite.Id;
			foreach (Animation animation in m_animations)
			{
				float frameEndTime = 0f;
				foreach (FrameTiming frameTiming in animation.Frames)
				{
					frameEndTime += frameTiming.Time;
					frameTiming.EndTime = frameEndTime;
					SpriteData spriteData = db.Find(frameTiming.Id);
					m_sprite.SelectSprite(spriteData, true);
					frameTiming.Mesh = m_sprite.GetComponent<MeshFilter>().sharedMesh;
				}
			}
			m_sprite.SelectSprite(db.Find(id), true);
			m_initialized = true;
		}

		private void Awake()
		{
			if (!m_initialized)
			{
				m_sprite = GetComponent<global::RiseAndSwine.Ui.Sprite>();
				m_meshFilter = GetComponent<MeshFilter>();
				m_timer = 0f;
				m_frame = 0;
				InitializeAnimations(Singleton<RuntimeSpriteDatabase>.Instance);
			}
		}

		private void Update()
		{
			if (m_currentAnimation != null)
			{
				m_timer += Time.deltaTime;
				if (m_timer >= m_currentAnimation.Frames[m_frame].EndTime)
				{
					if (m_frame >= m_currentAnimation.Frames.Count - 1)
					{
						if (m_nextAnimation != null)
						{
							PlayImmediately(m_nextAnimation);
						}
						else if (m_currentAnimation.Loop)
						{
							m_frame = 0;
							m_timer = 0f;
							m_meshFilter.sharedMesh = m_currentAnimation.Frames[m_frame].Mesh;
						}
					}
					else
					{
						m_frame++;
						m_meshFilter.sharedMesh = m_currentAnimation.Frames[m_frame].Mesh;
					}
				}
			}
		}

		public OnPlay PlayCallback { get; set; }

		[SerializeField]
		private List<Animation> m_animations = new List<Animation>();

		[SerializeField]
		private List<SpriteAnimation> m_childAnimations;

		[FormerlySerializedAs("m_AutoPlay")]
		[SerializeField]
		private bool m_autoPlay;

		[FormerlySerializedAs("m_AutoPlayName")]
		[SerializeField]
		private string m_autoPlayName;

		[SerializeField]
		private bool m_useTestKeys;

		private Sprite m_sprite;

		private float m_timer;

		private int m_frame;

		private Animation m_currentAnimation;

		private Animation m_nextAnimation;

		private MeshFilter m_meshFilter;

		private bool m_initialized;

		public delegate void OnPlay(string name);

		[Serializable]
		public class Animation
		{
			public Animation(string name)
			{
				Name = name;
				Frames = new List<FrameTiming>();
			}

			public Animation()
			{
				Name = string.Empty;
				Frames = new List<FrameTiming>();
			}

			[FormerlySerializedAs("name")]
			public string Name;

			[FormerlySerializedAs("loop")]
			public bool Loop;

			[FormerlySerializedAs("frames")]
			public List<FrameTiming> Frames;
		}

		[Serializable]
		public class FrameTiming
		{
			// A frame is a quad: its UV corners run bottom left, top left, top
			// right, bottom right.
			private const int QuadCornerCount = 4;

			private const int BottomRightCorner = 3;

			// How long a frame shows, in seconds, unless the animation sets it.
			private const float DefaultFrameSeconds = 0.2f;

			public FrameTiming(string id, float time, Rect uvRect)
			{
				Id = id;
				Time = time;
				TimeText = Time.ToString();
				UV = new Vector2[QuadCornerCount];
				UV[0].x = uvRect.x;
				UV[0].y = uvRect.y;
				UV[1].x = uvRect.x;
				UV[1].y = uvRect.y + uvRect.height;
				UV[2].x = uvRect.x + uvRect.width;
				UV[2].y = uvRect.y + uvRect.height;
				UV[BottomRightCorner].x = uvRect.x + uvRect.width;
				UV[BottomRightCorner].y = uvRect.y;
			}

			[FormerlySerializedAs("id")]
			public string Id;

			[FormerlySerializedAs("time")]
			public float Time = DefaultFrameSeconds;

			[NonSerialized]
			public float EndTime;

			[NonSerialized]
			public Vector2[] UV;

			[NonSerialized]
			public string TimeText;

			[NonSerialized]
			public Mesh Mesh;
		}
	}
}
