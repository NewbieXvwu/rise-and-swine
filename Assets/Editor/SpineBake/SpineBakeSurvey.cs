using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Spine;
using Spine.Unity;
using UnityEditor;
using UnityEngine;
using Animation = Spine.Animation;

// Temporary audit survey: exact bone and vertex mismatches per rig.
public static class SpineBakeSurvey
{
	public static string Run(string only = null)
	{
		var rigs = new List<SpineBakeParity.Rig>();
		rigs.Add(SpineBakeParity.ElPorkado);
		rigs.AddRange(SpineBakeParity.Batch1);
		rigs.AddRange(SpineBakeParity.Batch2);
		rigs.AddRange(SpineBakeParity.Batch3);
		rigs.AddRange(SpineBakeParity.Batch4);
		rigs.AddRange(SpineBakeParity.Batch5);
		rigs.AddRange(SpineBakeParity.Batch6);
		rigs.AddRange(SpineBakeParity.Batch7);
		rigs.AddRange(SpineBakeParity.Batch7Constraints);
		rigs.AddRange(SpineBakeParity.Batch8Ik);
		var report = new StringBuilder();
		foreach (SpineBakeParity.Rig rig in rigs)
		{
			if (only != null && rig.Name != only) continue;
			try
			{
				report.AppendLine(SurveyRig(rig));
			}
			catch (Exception e)
			{
				report.AppendLine(rig.Name + ": EXCEPTION " + e.Message);
			}
		}
		return report.ToString();
	}

	private static string SurveyRig(SpineBakeParity.Rig rig)
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		SkeletonData data = dataAsset.GetSkeletonData(false);
		int boneBad = 0, boneAll = 0, regionBad = 0, regionAll = 0, meshBad = 0, meshAll = 0;
		string boneFirst = null, regionFirst = null, meshFirst = null;
		using (var baked = new SpineBakeParity.BakedInstance(rig.PrefabPath, dataAsset, playerPath: rig.PlayerPath))
		{
			var reference = new Skeleton(data);
			reference.SetSkin(string.IsNullOrEmpty(rig.SkinName) ? data.DefaultSkin : data.FindSkin(rig.SkinName));
			SpineBakeParity.LiveInstance live = null;
			if (baked.Playback.GetComponentsInChildren<SpineCompactBoneOverride>(true).Length > 0)
			{
				live = new SpineBakeParity.LiveInstance(dataAsset, baked.Playback);
			}
			try
			{
				foreach (Animation animation in data.Animations)
				{
					foreach (bool loop in new[] { false, true })
					{
						float span = loop ? Mathf.Max(animation.Duration * 2f, 0.1f) : animation.Duration + 0.25f;
						foreach (float time in SpineBakeParity.SampleTimes(animation, span))
						{
							if (live == null) SpineBakeParity.SamplePose(reference, animation, baked.Playback, time, loop);
							else
							{
								live.Sample(animation, time, loop);
								SpineBakeParity.SampleCompact(animation, baked.Playback, time, loop);
							}
							Skeleton expected = live != null ? live.Skeleton : reference;
							string label = string.Format(CultureInfo.InvariantCulture, "{0} {1} t={2:R}", animation.Name, loop ? "loop" : "once", time);
							SpineCompactSkeleton compact = baked.Playback.Skeleton;
							foreach (Bone bone in expected.Bones)
							{
								boneAll++;
								if (!compact.GetBoneWorld(bone.Data.Name, out float a, out float b, out float c, out float d, out float x, out float y))
								{
									boneBad++;
									boneFirst = boneFirst ?? label + " missing " + bone.Data.Name;
									continue;
								}
								if (!Eq(a, bone.A) || !Eq(b, bone.B) || !Eq(c, bone.C) || !Eq(d, bone.D) || !Eq(x, bone.WorldX) || !Eq(y, bone.WorldY))
								{
									boneBad++;
									boneFirst = boneFirst ?? string.Format(CultureInfo.InvariantCulture, "{0} {1} compact ({2:R},{3:R},{4:R},{5:R},{6:R},{7:R}) spine ({8:R},{9:R},{10:R},{11:R},{12:R},{13:R})", label, bone.Data.Name, a, b, c, d, x, y, bone.A, bone.B, bone.C, bone.D, bone.WorldX, bone.WorldY);
								}
							}
							var vertices = new List<Vector3>();
							compact.Mesh.GetVertices(vertices);
							int cursor = 0;
							foreach (Slot slot in expected.DrawOrder)
							{
								if (slot.Attachment == null || slot.Attachment is PathAttachment) continue;
								if (slot.Attachment is RegionAttachment region)
								{
									var world = new float[8];
									region.ComputeWorldVertices(slot.Bone, world);
									int[] order = { 0, 6, 2, 4 };
									for (int k = 0; k < 4; k++)
									{
										regionAll++;
										Vector3 v = cursor + k < vertices.Count ? vertices[cursor + k] : new Vector3(float.NaN, float.NaN, 0f);
										if (!Eq(v.x, world[order[k]]) || !Eq(v.y, world[order[k] + 1]))
										{
											regionBad++;
											regionFirst = regionFirst ?? string.Format(CultureInfo.InvariantCulture, "{0} {1}/{2} k={3} compact ({4:R},{5:R}) spine ({6:R},{7:R})", label, slot.Data.Name, region.Name, k, v.x, v.y, world[order[k]], world[order[k] + 1]);
										}
									}
									cursor += 4;
								}
								else if (slot.Attachment is MeshAttachment mesh)
								{
									var world = new float[mesh.WorldVerticesLength];
									mesh.ComputeWorldVertices(slot, world);
									for (int k = 0; k < world.Length / 2; k++)
									{
										meshAll++;
										Vector3 v = cursor + k < vertices.Count ? vertices[cursor + k] : new Vector3(float.NaN, float.NaN, 0f);
										if (!Eq(v.x, world[k * 2]) || !Eq(v.y, world[k * 2 + 1]))
										{
											meshBad++;
											meshFirst = meshFirst ?? string.Format(CultureInfo.InvariantCulture, "{0} {1}/{2} k={3} weighted={8} compact ({4:R},{5:R}) spine ({6:R},{7:R})", label, slot.Data.Name, mesh.Name, k, v.x, v.y, world[k * 2], world[k * 2 + 1], mesh.Bones != null);
										}
									}
									cursor += world.Length / 2;
								}
							}
						}
					}
				}
			}
			finally
			{
				live?.Dispose();
			}
		}
		return string.Format(CultureInfo.InvariantCulture, "{0}: bones {1}/{2} regions {3}/{4} meshes {5}/{6}\n  bone: {7}\n  region: {8}\n  mesh: {9}", rig.Name, boneBad, boneAll, regionBad, regionAll, meshBad, meshAll, boneFirst, regionFirst, meshFirst);
	}

	private static bool Eq(float left, float right) => BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);
}
