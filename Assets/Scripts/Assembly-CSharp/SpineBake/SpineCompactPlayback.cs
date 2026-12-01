using UnityEngine;

/// <summary>
/// Plays baked Spine 3.4 clips the way SkeletonAnimation (and, with the
/// real-time clock, RealtimeSkeletonAnimation) played the source rig: the same
/// AnimationState and track entries (SpineCompactAnimationState), the same
/// Awake, Update and LateUpdate phases, and the same initial-animation rule.
/// Only Animation.Apply is replaced by the baked timelines in
/// SpineCompactSkeleton. Consumers use State exactly as they used
/// SkeletonAnimation.state.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpineCompactPlayback : MonoBehaviour
{
	public enum TimeSource
	{
		Scaled,
		RealTime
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

	private byte[] m_Data;

	private bool m_Valid;

	private SpineCompactSkeleton m_Skeleton;

	private SpineCompactAnimationState m_State;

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

	/// <summary>
	/// Shows or hides the whole skeleton, as toggling the source's single
	/// MeshRenderer did. Which attachment each slot shows is unaffected.
	/// </summary>
	public void SetVisible(bool visible)
	{
		foreach (SpineBakedRenderer renderer in SpineCompactSkeleton.CollectOwnRenderers(transform))
		{
			MeshRenderer mesh = renderer.GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.enabled = visible;
			}
		}
	}

	/// <summary>SkeletonRenderer/SkeletonAnimation.Initialize.</summary>
	public void Initialize(bool overwrite)
	{
		if (m_Valid && !overwrite)
		{
			return;
		}
		m_Skeleton?.DestroyMeshes();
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
		Initialize(false);
	}

	private void Update()
	{
		Update(m_TimeSource == TimeSource.RealTime ? GameTime.RealTimeDelta : UnityEngine.Time.deltaTime);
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
		m_Skeleton.UpdateFollowers();
	}

	/// <summary>SkeletonRenderer.LateUpdate: bring the renderers up to the pose.</summary>
	public void LateUpdate()
	{
		if (!m_Valid)
		{
			return;
		}
		m_Skeleton.UpdateRenderers();
	}

	private void OnDestroy()
	{
		m_Skeleton?.DestroyMeshes();
	}
}
