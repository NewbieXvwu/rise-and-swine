using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	/// <summary>The sounds a pig plays for one facial expression.</summary>
	[Serializable]
	public class PigExpressionSound
	{
		[FormerlySerializedAs("expression")]
		public Pig.Expressions Expression;

		[FormerlySerializedAs("soundFx")]
		public AudioSource[] SoundFx;
	}
}
