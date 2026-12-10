using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace RiseAndSwine.SpineBake
{
	/// <summary>
	/// A tiny little-endian binary encoding for SpineCompactClipData. Keeping the
	/// arrays in one byte[] avoids Unity serialising 30 field names and array
	/// headers for every bone track. SBC7 adds skins, slot setup keys, raw region
	/// offsets and bone lengths to the earlier track, geometry and event data.
	/// The baker writes SBC8 when any clip has deform timelines, and SBC7 otherwise.
	/// Older versions are read while rebaking their consumers and for the
	/// loot wheel pilot, which still carries its version 2 clip.
	/// </summary>
	public static class SpineCompactFormat
	{
		// "SBC" and the version digit in ASCII, most significant byte first.
		private const int Magic8 = 0x53424338;

		private const int Magic7 = 0x53424337;

		private const int Magic2 = 0x53424332;

		private const int Magic6 = 0x53424336;

		// The header is the magic and the clip count, one int each.
		private const int HeaderSize = 8;

		// The version that added each part of a clip. Version 3 added the bone
		// inheritance flags and shear, version 4 mesh triangles and weights, version 5
		// constraints, version 7 (the current layout) skins, slot setup keys, raw region
		// offsets and bone lengths, and version 8 deform timelines.
		private const int InheritanceAndShearVersion = 3;

		private const int MeshTrianglesVersion = 4;

		private const int ConstraintsVersion = 5;

		private const int CurrentLayoutVersion = 7;

		private const int DeformsVersion = 8;

		// An old ear track's setup: position x and y, rotation, and scale x and y.
		private const int LegacyEarSetupFloatCount = 5;

		public static byte[] Pack(SpineCompactClipData[] clips)
		{
			using (var stream = new MemoryStream())
			using (var writer = new BinaryWriter(stream, Encoding.UTF8))
			{
				bool hasDeforms = clips != null && Array.Exists(clips, clip => clip.Deforms.Length > 0);
				writer.Write(hasDeforms ? Magic8 : Magic7);
				writer.Write(clips != null ? clips.Length : 0);
				if (clips != null)
				{
					foreach (SpineCompactClipData clip in clips)
					{
						WriteClip(writer, clip, hasDeforms);
					}
				}
				writer.Flush();
				return stream.ToArray();
			}
		}

		public static SpineCompactClipData[] Unpack(byte[] data)
		{
			if (data == null || data.Length < HeaderSize)
			{
				return new SpineCompactClipData[0];
			}
			using (var stream = new MemoryStream(data))
			using (var reader = new BinaryReader(stream, Encoding.UTF8))
			{
				int magic = reader.ReadInt32();
				if (magic < Magic2 || magic > Magic8 || magic == Magic6)
				{
					Debug.LogError("SpineCompactFormat: invalid compact clip file; rebake it.");
					return new SpineCompactClipData[0];
				}
				int count = reader.ReadInt32();
				var clips = new SpineCompactClipData[count];
				for (int i = 0; i < count; i++)
				{
					clips[i] = ReadClip(reader, magic - Magic2 + 2);
				}
				return clips;
			}
		}

		private static void WriteClip(BinaryWriter writer, SpineCompactClipData clip, bool hasDeforms)
		{
			writer.Write(clip.Name ?? string.Empty);
			writer.Write(clip.Duration);
			writer.Write(clip.SlotCount);
			WriteArray(writer, clip.SlotAttachments, WriteNullableString);
			WriteArray(writer, clip.Skins, (w, item) =>
			{
				w.Write(item.Name ?? string.Empty);
				WriteInts(w, item.Slots);
				WriteArray(w, item.Keys, (ww, key) => ww.Write(key ?? string.Empty));
				WriteArray(w, item.Names, (ww, name) => ww.Write(name ?? string.Empty));
				WriteBytes(w, item.Kinds);
			});
			WriteArray(writer, clip.Setup, (w, item) =>
			{
				w.Write(item.Path ?? string.Empty);
				WriteVector3(w, item.Position);
				w.Write(item.Rotation);
				WriteVector3(w, item.Scale);
				w.Write(item.InheritRotation);
				w.Write(item.InheritScale);
				w.Write(item.ShearX);
				w.Write(item.ShearY);
				w.Write(item.Length);
			});
			WriteArray(writer, clip.Constraints, (w, item) =>
			{
				w.Write(item.Kind);
				w.Write(item.Name ?? string.Empty);
				WriteArray(w, item.BonePaths, (ww, path) => ww.Write(path ?? string.Empty));
				w.Write(item.TargetPath ?? string.Empty);
				w.Write(item.TargetSlotIndex);
				w.Write(item.PathName ?? string.Empty);
				w.Write(item.OffsetRotation);
				w.Write(item.OffsetX);
				w.Write(item.OffsetY);
				w.Write(item.OffsetScaleX);
				w.Write(item.OffsetScaleY);
				w.Write(item.OffsetShearY);
				w.Write(item.RotateMix);
				w.Write(item.TranslateMix);
				w.Write(item.ScaleMix);
				w.Write(item.ShearMix);
				w.Write(item.Mix);
				w.Write(item.BendDirection);
				w.Write(item.Position);
				w.Write(item.Spacing);
				w.Write(item.PositionMode);
				w.Write(item.SpacingMode);
				w.Write(item.RotateMode);
				WriteFloats(w, item.PathVertices);
				WriteFloats(w, item.PathLengths);
				w.Write(item.PathClosed);
				w.Write(item.PathConstantSpeed);
			});
			WriteArray(writer, clip.ConstraintTracks, (w, item) =>
			{
				w.Write(item.Kind);
				w.Write(item.ConstraintIndex);
				WriteFloats(w, item.Times);
				WriteFloats(w, item.Values);
				WriteBytes(w, item.CurveTypes);
				WriteInts(w, item.CurveOffsets);
			});
			WriteArray(writer, clip.Bones, (w, item) =>
			{
				w.Write(item.Path ?? string.Empty);
				w.Write(item.Kind);
				w.Write(item.DataX);
				w.Write(item.DataY);
				w.Write(item.DataRotation);
				w.Write(item.DataScaleX);
				w.Write(item.DataScaleY);
				WriteFloats(w, item.Times);
				WriteFloats(w, item.X);
				WriteFloats(w, item.Y);
				WriteBytes(w, item.CurveTypes);
				WriteInts(w, item.CurveOffsets);
			});
			WriteArray(writer, clip.Slots, (w, item) =>
			{
				w.Write(item.SlotIndex);
				WriteFloats(w, item.Times);
				WriteArray(w, item.AttachmentNames, WriteNullableString);
			});
			WriteArray(writer, clip.Colors, (w, item) =>
			{
				w.Write(item.SlotIndex);
				WriteFloats(w, item.Times);
				WriteArray(w, item.Colors, (ww, color) =>
				{
					ww.Write(color.r);
					ww.Write(color.g);
					ww.Write(color.b);
					ww.Write(color.a);
				});
				WriteBytes(w, item.CurveTypes);
				WriteInts(w, item.CurveOffsets);
			});
			writer.Write(clip.DrawOrder != null);
			if (clip.DrawOrder != null)
			{
				WriteFloats(writer, clip.DrawOrder.Times);
				WriteArray(writer, clip.DrawOrder.Orders, (w, order) =>
				{
					w.Write(order != null);
					if (order != null)
					{
						WriteInts(w, order);
					}
				});
			}
			WriteFloats(writer, clip.CurveCatalog);
			var geometryBones = new System.Collections.Generic.List<string>();
			var geometryBoneIndex = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);
			foreach (SpineCompactGeometry geometry in clip.Geometry ?? Array.Empty<SpineCompactGeometry>())
			{
				if (geometry.BonePaths == null) continue;
				foreach (string[] paths in geometry.BonePaths)
				{
					foreach (string path in paths)
					{
						if (path != null && !geometryBoneIndex.ContainsKey(path))
						{
							geometryBoneIndex[path] = geometryBones.Count;
							geometryBones.Add(path);
						}
					}
				}
			}
			WriteArray(writer, geometryBones.ToArray(), (w, path) => w.Write(path ?? string.Empty));
			WriteArray(writer, clip.Geometry, (w, item) =>
			{
				w.Write(item.Offsets != null);
				if (item.Offsets != null)
				{
					WriteFloats(w, item.Offsets);
				}
				WriteArray(w, item.Vertices, (ww, vertex) => WriteVector3(ww, vertex));
				WriteArray(w, item.UVs, (ww, uv) =>
				{
					ww.Write(uv.x);
					ww.Write(uv.y);
				});
				WriteArray(w, item.Triangles, (ww, index) => ww.Write(index));
				w.Write(item.BonePaths != null);
				if (item.BonePaths != null)
				{
					WriteArray(w, item.BonePaths, (ww, paths) => WriteArray(ww, paths, (www, path) => www.Write(geometryBoneIndex[path])));
					WriteArray(w, item.BoneWeights, (ww, weights) => WriteArray(ww, weights, (www, weight) => www.Write(weight)));
					WriteArray(w, item.BoneOffsets, (ww, offsets) => WriteArray(ww, offsets, (www, offset) => { www.Write(offset.x); www.Write(offset.y); }));
				}
			});
			WriteArray(writer, clip.Events, (w, item) =>
			{
				w.Write(item.Time);
				w.Write(item.Name ?? string.Empty);
				w.Write(item.Int);
				w.Write(item.Float);
				WriteNullableString(w, item.String);
			});
			if (hasDeforms)
			{
				WriteArray(writer, clip.Deforms, (w, track) =>
				{
					w.Write(track.SlotIndex);
					WriteArray(w, track.MeshIndices, (ww, index) => ww.Write(index));
					WriteFloats(w, track.Times);
					WriteArray(w, track.Vertices, WriteFloats);
					WriteArray(w, track.CurveTypes, (ww, type) => ww.Write(type));
					WriteArray(w, track.CurveOffsets, (ww, offset) => ww.Write(offset));
				});
			}
		}

		private static SpineCompactClipData ReadClip(BinaryReader reader, int version)
		{
			bool current = version >= CurrentLayoutVersion;
			var clip = new SpineCompactClipData
			{
				Name = reader.ReadString(),
				Duration = reader.ReadSingle(),
				SlotCount = reader.ReadInt32(),
			};
			clip.SlotAttachments = current ? ReadArray(reader, ReadNullableString) : Array.Empty<string>();
			clip.Skins = current ? ReadArray(reader, r => new SpineCompactSkin
			{
				Name = r.ReadString(),
				Slots = ReadInts(r),
				Keys = ReadArray(r, rr => rr.ReadString()),
				Names = ReadArray(r, rr => rr.ReadString()),
				Kinds = ReadBytes(r),
			}) : Array.Empty<SpineCompactSkin>();
			clip.Setup = ReadArray(reader, r => new SpineCompactBoneSetup
			{
				Path = r.ReadString(),
				Position = ReadVector3(r),
				Rotation = r.ReadSingle(),
				Scale = ReadVector3(r),
				InheritRotation = version < InheritanceAndShearVersion || r.ReadBoolean(),
				InheritScale = version < InheritanceAndShearVersion || r.ReadBoolean(),
				ShearX = version >= InheritanceAndShearVersion ? r.ReadSingle() : 0f,
				ShearY = version >= InheritanceAndShearVersion ? r.ReadSingle() : 0f,
				Length = current ? r.ReadSingle() : 0f,
			});
			clip.Constraints = version >= ConstraintsVersion ? ReadArray(reader, r => new SpineCompactConstraint
			{
				Kind = r.ReadInt32(),
				Name = r.ReadString(),
				BonePaths = ReadArray(r, rr => rr.ReadString()),
				TargetPath = r.ReadString(),
				TargetSlotIndex = r.ReadInt32(),
				PathName = r.ReadString(),
				OffsetRotation = r.ReadSingle(),
				OffsetX = r.ReadSingle(),
				OffsetY = r.ReadSingle(),
				OffsetScaleX = r.ReadSingle(),
				OffsetScaleY = r.ReadSingle(),
				OffsetShearY = r.ReadSingle(),
				RotateMix = r.ReadSingle(),
				TranslateMix = r.ReadSingle(),
				ScaleMix = r.ReadSingle(),
				ShearMix = r.ReadSingle(),
				Mix = current ? r.ReadSingle() : 1f,
				BendDirection = current ? r.ReadInt32() : 1,
				Position = r.ReadSingle(),
				Spacing = r.ReadSingle(),
				PositionMode = r.ReadInt32(),
				SpacingMode = r.ReadInt32(),
				RotateMode = r.ReadInt32(),
				PathVertices = ReadFloats(r),
				PathLengths = ReadFloats(r),
				PathClosed = r.ReadBoolean(),
				PathConstantSpeed = r.ReadBoolean(),
			}) : Array.Empty<SpineCompactConstraint>();
			clip.ConstraintTracks = version >= ConstraintsVersion ? ReadArray(reader, r => new SpineCompactConstraintTrack
			{
				Kind = r.ReadInt32(),
				ConstraintIndex = r.ReadInt32(),
				Times = ReadFloats(r),
				Values = ReadFloats(r),
				CurveTypes = ReadBytes(r),
				CurveOffsets = ReadInts(r),
			}) : Array.Empty<SpineCompactConstraintTrack>();
			clip.Bones = current ? ReadArray(reader, ReadBoneTrack) : ReadArray(reader, ReadLegacyBoneTrack);
			if (!current) ReadLegacyEarTracks(reader);
			clip.Followers = current ? Array.Empty<SpineCompactFollowerTrack>() : ReadArray(reader, r => new SpineCompactFollowerTrack
			{
				Path = r.ReadString(),
				HasX = r.ReadBoolean(),
				HasY = r.ReadBoolean(),
				HasRotation = r.ReadBoolean(),
				HasScaleX = r.ReadBoolean(),
				HasScaleY = r.ReadBoolean(),
				HasScaleZ = r.ReadBoolean(),
				DataX = r.ReadSingle(),
				DataY = r.ReadSingle(),
				DataRotation = r.ReadSingle(),
				DataScaleX = r.ReadSingle(),
				DataScaleY = r.ReadSingle(),
				DataScaleZ = r.ReadSingle(),
				Times = ReadFloats(r),
				X = ReadFloats(r),
				Y = ReadFloats(r),
				Rotation = ReadFloats(r),
				ScaleX = ReadFloats(r),
				ScaleY = ReadFloats(r),
				ScaleZ = ReadFloats(r),
				CurveTypes = ReadBytes(r),
				CurveOffsets = ReadInts(r),
				Curves = ReadFloats(r),
			});
			clip.Slots = ReadArray(reader, ReadSlotTrack);
			clip.Colors = ReadArray(reader, r =>
			{
				SpineCompactColorTrack track = ReadColorTrack(r);
				if (!current) ReadFloats(r);
				return track;
			});
			clip.DrawOrder = ReadDrawOrder(reader);
			clip.FollowerSetup = current ? Array.Empty<SpineCompactTransformSetup>() : ReadArray(reader, r => new SpineCompactTransformSetup
			{
				Path = r.ReadString(),
				Position = ReadVector3(r),
				Rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
				Scale = ReadVector3(r),
			});
			clip.CurveCatalog = ReadFloats(reader);
			string[] geometryBones = current ? ReadArray(reader, r => r.ReadString()) : null;
			clip.Geometry = ReadArray(reader, r =>
			{
				var geometry = new SpineCompactGeometry
				{
					Offsets = current && r.ReadBoolean() ? ReadFloats(r) : null,
					Vertices = ReadArray(r, ReadVector3),
					UVs = ReadArray(r, rr => new Vector2(rr.ReadSingle(), rr.ReadSingle())),
					Triangles = version >= MeshTrianglesVersion ? ReadInts(r) : Array.Empty<int>(),
				};
				if (version >= MeshTrianglesVersion && r.ReadBoolean())
				{
					geometry.BonePaths = ReadArray(r, rr => ReadArray(rr, rrr => current ? geometryBones[rrr.ReadInt32()] : rrr.ReadString()));
					geometry.BoneWeights = ReadArray(r, rr => ReadArray(rr, rrr => rrr.ReadSingle()));
					geometry.BoneOffsets = ReadArray(r, rr => ReadArray(rr, rrr => new Vector2(rrr.ReadSingle(), rrr.ReadSingle())));
				}
				return geometry;
			});
			clip.Events = ReadArray(reader, ReadEvent);
			if (version >= DeformsVersion)
			{
				clip.Deforms = ReadArray(reader, r => new SpineCompactDeformTrack
				{
					SlotIndex = r.ReadInt32(),
					MeshIndices = ReadInts(r),
					Times = ReadFloats(r),
					Vertices = ReadArray(r, ReadFloats),
					CurveTypes = ReadBytes(r),
					CurveOffsets = ReadInts(r),
				});
			}
			return clip;
		}

		private static SpineCompactBoneTrack ReadBoneTrack(BinaryReader r)
		{
			return new SpineCompactBoneTrack
			{
				Path = r.ReadString(),
				Kind = r.ReadInt32(),
				DataX = r.ReadSingle(),
				DataY = r.ReadSingle(),
				DataRotation = r.ReadSingle(),
				DataScaleX = r.ReadSingle(),
				DataScaleY = r.ReadSingle(),
				Times = ReadFloats(r),
				X = ReadFloats(r),
				Y = ReadFloats(r),
				CurveTypes = ReadBytes(r),
				CurveOffsets = ReadInts(r),
			};
		}

		private static SpineCompactBoneTrack ReadLegacyBoneTrack(BinaryReader r)
		{
			SpineCompactBoneTrack track = ReadBoneTrack(r);
			ReadFloats(r);
			return track;
		}

		private static void ReadLegacyEarTracks(BinaryReader reader)
		{
			// ElPorkado is rebaked with ordinary bone tracks and inheritance
			// flags. Consume its old ear tracks so its prefab can load to migrate.
			for (int count = reader.ReadInt32(); count > 0; count--)
			{
				reader.ReadString(); // Ear path.
				reader.ReadString(); // Face path.
				int chainLength = reader.ReadInt32();
				for (int i = 0; i < chainLength; i++) reader.ReadString();
				reader.ReadInt32(); // Channel kind.
				for (int i = 0; i < LegacyEarSetupFloatCount; i++) reader.ReadSingle(); // Setup position, rotation and scale.
				ReadFloats(reader); // Times.
				ReadFloats(reader); // X.
				ReadFloats(reader); // Y.
				ReadBytes(reader); // Curve types.
				ReadInts(reader); // Curve offsets.
			}
		}

		private static SpineCompactSlotTrack ReadSlotTrack(BinaryReader r)
		{
			return new SpineCompactSlotTrack
			{
				SlotIndex = r.ReadInt32(),
				Times = ReadFloats(r),
				AttachmentNames = ReadArray(r, ReadNullableString),
			};
		}

		private static SpineCompactColorTrack ReadColorTrack(BinaryReader r)
		{
			return new SpineCompactColorTrack
			{
				SlotIndex = r.ReadInt32(),
				Times = ReadFloats(r),
				Colors = ReadArray(r, rr => new Color(rr.ReadSingle(), rr.ReadSingle(), rr.ReadSingle(), rr.ReadSingle())),
				CurveTypes = ReadBytes(r),
				CurveOffsets = ReadInts(r),
			};
		}

		private static SpineCompactDrawOrderTrack ReadDrawOrder(BinaryReader reader)
		{
			if (!reader.ReadBoolean())
			{
				return null;
			}
			return new SpineCompactDrawOrderTrack
			{
				Times = ReadFloats(reader),
				Orders = ReadArray(reader, r => r.ReadBoolean() ? ReadInts(r) : null),
			};
		}

		private static SpineCompactEvent ReadEvent(BinaryReader r)
		{
			return new SpineCompactEvent
			{
				Time = r.ReadSingle(),
				Name = r.ReadString(),
				Int = r.ReadInt32(),
				Float = r.ReadSingle(),
				String = ReadNullableString(r),
			};
		}

		private static void WriteNullableString(BinaryWriter writer, string value)
		{
			writer.Write(value != null);
			if (value != null)
			{
				writer.Write(value);
			}
		}

		private static string ReadNullableString(BinaryReader reader)
		{
			return reader.ReadBoolean() ? reader.ReadString() : null;
		}

		private static void WriteVector3(BinaryWriter writer, Vector3 value)
		{
			writer.Write(value.x);
			writer.Write(value.y);
			writer.Write(value.z);
		}

		private static Vector3 ReadVector3(BinaryReader reader)
		{
			return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
		}

		private static void WriteFloats(BinaryWriter writer, float[] values)
		{
			int count = values != null ? values.Length : 0;
			writer.Write(count);
			for (int i = 0; i < count; i++)
			{
				writer.Write(values[i]);
			}
		}

		private static float[] ReadFloats(BinaryReader reader)
		{
			int count = reader.ReadInt32();
			var values = new float[count];
			for (int i = 0; i < count; i++)
			{
				values[i] = reader.ReadSingle();
			}
			return values;
		}

		private static void WriteInts(BinaryWriter writer, int[] values)
		{
			int count = values != null ? values.Length : 0;
			writer.Write(count);
			for (int i = 0; i < count; i++)
			{
				writer.Write(values[i]);
			}
		}

		private static int[] ReadInts(BinaryReader reader)
		{
			int count = reader.ReadInt32();
			var values = new int[count];
			for (int i = 0; i < count; i++)
			{
				values[i] = reader.ReadInt32();
			}
			return values;
		}

		private static void WriteBytes(BinaryWriter writer, byte[] values)
		{
			int count = values != null ? values.Length : 0;
			writer.Write(count);
			if (count > 0)
			{
				writer.Write(values);
			}
		}

		private static byte[] ReadBytes(BinaryReader reader)
		{
			int count = reader.ReadInt32();
			return count > 0 ? reader.ReadBytes(count) : new byte[0];
		}

		private static void WriteArray<T>(BinaryWriter writer, T[] values, System.Action<BinaryWriter, T> write)
		{
			int count = values != null ? values.Length : 0;
			writer.Write(count);
			for (int i = 0; i < count; i++)
			{
				write(writer, values[i]);
			}
		}

		private static T[] ReadArray<T>(BinaryReader reader, System.Func<BinaryReader, T> read)
		{
			int count = reader.ReadInt32();
			var values = new T[count];
			for (int i = 0; i < count; i++)
			{
				values[i] = read(reader);
			}
			return values;
		}
	}
}
