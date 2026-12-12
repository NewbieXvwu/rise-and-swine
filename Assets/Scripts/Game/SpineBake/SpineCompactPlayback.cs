using System;
using UnityEngine;

namespace RiseAndSwine.SpineBake
{
	/// <summary>
	/// Plays baked Spine 3.4 clips the way SkeletonAnimation (and, with the
	/// real-time clock, RealtimeSkeletonAnimation) played the source rig: the same
	/// AnimationState and track entries (SpineCompactAnimationState), the same
	/// Awake, Update and LateUpdate phases, and the same initial-animation rule.
	/// Only Animation.Apply is replaced by the baked timelines in
	/// SpineCompactSkeleton. Consumers use State exactly as they used
	/// SkeletonAnimation.state, and the skeleton draws through the source
	/// MeshRenderer on this GameObject, as SkeletonRenderer did. In Edit mode it
	/// only shows the setup pose (a mesh that is never saved).
	/// </summary>
	[ExecuteAlways]
	[DisallowMultipleComponent]
	[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
	public sealed class SpineCompactPlayback : MonoBehaviour
	{
		/// <summary>Which clock advances the playback: game time, or GameTime.RealTimeDelta.</summary>
		public enum TimeSource
		{
			Scaled,
			RealTime
		}

		/// <summary>GameTime.RealTimeDelta, which GameTime sets here when Play mode starts (subsystem registration, before any Update): the game uses SpineBake, not the other way round.</summary>
		internal static Func<float> RealTimeDelta { get; set; }

		private static bool s_reportedMissingRealTime;

		// Without a domain reload, report a missing clock again in the next Play session.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_reportedMissingRealTime = false;
		}

		[SerializeField]
		private TextAsset m_Clip;

		/// <summary>SkeletonAnimation._animationName: set on track 0 in Awake when not empty.</summary>
		[SerializeField]
		private string m_AnimationName;

		/// <summary>SkeletonAnimation.loop: the loop flag of that initial animation.</summary>
		[SerializeField]
		private bool m_Loop;

		/// <summary>SkeletonAnimation.timeScale.</summary>
		[SerializeField]
		private float m_TimeScale = 1f;

		/// <summary>RealTime for a source that was a RealtimeSkeletonAnimation.</summary>
		[SerializeField]
		private TimeSource m_TimeSource;

		/// <summary>The SkeletonDataAsset's default mix.</summary>
		[SerializeField]
		private float m_DefaultMix;

		/// <summary>SkeletonRenderer.initialSkinName: applied by Initialize unless empty or "default".</summary>
		[SerializeField]
		private string m_InitialSkinName = "default";

		private byte[] m_Data;

		private bool m_Valid;

		private SpineCompactSkeleton m_Skeleton;

		private SpineCompactAnimationState m_State;

		private SpineCompactSkeleton m_Preview;

		/// <summary>The animation state; null until Awake or Initialize, as SkeletonAnimation.state.</summary>
		public SpineCompactAnimationState State => m_State;

		public SpineCompactSkeleton Skeleton
		{
			get
			{
				Initialize(false);
				return m_Skeleton;
			}
		}

		public bool Valid => m_Valid;

		public TextAsset Clip => m_Clip;

		public string AnimationName => m_AnimationName;

		public bool Loop => m_Loop;

		public float TimeScale
		{
			get => m_TimeScale;
			set => m_TimeScale = value;
		}

		public TimeSource CurrentTimeSource => m_TimeSource;

		public float DefaultMix => m_DefaultMix;

		/// <summary>SkeletonRenderer.initialSkinName; call Initialize(true) afterwards to apply it, as the workshop's alien conversion does.</summary>
		public string InitialSkinName
		{
			get => m_InitialSkinName;
			set => m_InitialSkinName = value;
		}

		/// <summary>Set by the cutover and tests; call Initialize(true) afterwards to apply it.</summary>
		public void Configure(TextAsset clip, string animationName, bool loop)
		{
			m_Clip = clip;
			m_Data = null;
			m_AnimationName = animationName;
			m_Loop = loop;
		}

		/// <summary>Test entry point, so a packed clip does not need an asset.</summary>
		public void Configure(byte[] data, string animationName, bool loop)
		{
			m_Clip = null;
			m_Data = data;
			m_AnimationName = animationName;
			m_Loop = loop;
		}

		public void SetTimeSource(TimeSource source)
		{
			m_TimeSource = source;
		}

		public void SetDefaultMix(float duration)
		{
			m_DefaultMix = duration;
		}

		/// <summary>SkeletonRenderer/SkeletonAnimation.Initialize.</summary>
		public void Initialize(bool overwrite)
		{
			if (m_Valid && !overwrite)
			{
				return;
			}
			ReleasePreview();
			m_Skeleton?.DestroyMesh();
			m_Skeleton = null;
			m_State = null;
			m_Valid = false;
			byte[] data = m_Clip != null ? m_Clip.bytes : m_Data;
			if (data == null)
			{
				return;
			}
			SpineCompactClipData[] clips = SpineCompactFormat.Unpack(data);
			if (clips.Length == 0)
			{
				Debug.LogError("SpineCompactPlayback on " + name + ": the compact clip file has no clips.", this);
				return;
			}
			m_Skeleton = new SpineCompactSkeleton(transform, clips);
			ApplyInitialSkin(m_Skeleton);
			m_Valid = true;
			LateUpdate();
			m_State = new SpineCompactAnimationState(new SpineCompactAnimationStateData(clips) { DefaultMix = m_DefaultMix });
			if (!string.IsNullOrEmpty(m_AnimationName))
			{
				m_State.SetAnimation(0, m_AnimationName, m_Loop);
				Update(0f);
			}
		}

		private void Awake()
		{
			if (Application.isPlaying)
			{
				Initialize(false);
			}
		}

		private void OnEnable()
		{
			if (!Application.isPlaying && !m_Valid)
			{
				BuildPreview();
			}
		}

		private void Update()
		{
			if (Application.isPlaying)
			{
				Update(m_TimeSource == TimeSource.RealTime ? (RealTimeDelta ?? MissingRealTimeDelta)() : UnityEngine.Time.deltaTime);
			}
		}

		// A context that never ran GameTime's subsystem registration (a test
		// runner, a tool, a new player) would otherwise throw on every frame of
		// every real-time playback. Say why once and hold the pose: falling back
		// to another clock would play at a speed the game never had.
		private static float MissingRealTimeDelta()
		{
			if (!s_reportedMissingRealTime)
			{
				s_reportedMissingRealTime = true;
				Debug.LogError("SpineCompactPlayback.RealTimeDelta is not set: GameTime.ProvideSpineRealTime did not run before this Update, so real-time Spine playback is frozen.");
			}
			return 0f;
		}

		/// <summary>SkeletonAnimation.Update(float): advance the state, then apply it.</summary>
		public void Update(float deltaTime)
		{
			if (!m_Valid)
			{
				return;
			}
			deltaTime *= m_TimeScale;
			m_State.Update(deltaTime);
			m_State.Apply(m_Skeleton);
			m_Skeleton.UpdateTransforms();
		}

		/// <summary>SkeletonRenderer.LateUpdate: bring the renderers up to the pose.</summary>
		public void LateUpdate()
		{
			if (m_Valid)
			{
				m_Skeleton.UpdateMesh();
			}
			else if (m_Preview != null)
			{
				m_Preview.UpdateMesh();
			}
		}

		/// <summary>The setup pose from the current Transforms, for the Scene view and prefab previews.</summary>
		private void BuildPreview()
		{
			ReleasePreview();
			byte[] data = m_Clip != null ? m_Clip.bytes : m_Data;
			if (data == null)
			{
				return;
			}
			SpineCompactClipData[] clips = SpineCompactFormat.Unpack(data);
			if (clips.Length == 0)
			{
				return;
			}
			m_Preview = new SpineCompactSkeleton(transform, clips, false);
			ApplyInitialSkin(m_Preview);
			m_Preview.UpdateMesh();
		}

		/// <summary>SkeletonRenderer.Initialize: a skin other than "default" is set on the new skeleton.</summary>
		private void ApplyInitialSkin(SpineCompactSkeleton skeleton)
		{
			if (!string.IsNullOrEmpty(m_InitialSkinName) && m_InitialSkinName != "default")
			{
				skeleton.SetSkin(m_InitialSkinName);
			}
		}

		private void ReleasePreview()
		{
			m_Preview?.DestroyMesh();
			m_Preview = null;
		}

		private void OnDisable()
		{
			if (!Application.isPlaying)
			{
				ReleasePreview();
			}
		}

		private void OnDestroy()
		{
			ReleasePreview();
			m_Skeleton?.DestroyMesh();
		}
	}
}
