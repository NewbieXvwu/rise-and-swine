using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	[Serializable]
	public class PigExpressionSound
	{
		[FormerlySerializedAs("expression")]
		public Pig.Expressions Expression;

		[FormerlySerializedAs("soundFx")]
		public AudioSource[] SoundFx;
	}
}
