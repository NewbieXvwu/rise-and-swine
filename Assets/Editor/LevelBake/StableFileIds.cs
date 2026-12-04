using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Unity gives the objects of a newly saved prefab random local file IDs, so
// two bakes of the same level would write different files. The level baker
// renumbers a saved prefab from keys that say what each object is in the
// level (its record, its place in the record), so rebaking an unchanged level
// writes the same bytes and a rebake after a change shows only that change.
//
// The objects of a nested prefab instance have no IDs of their own: Unity
// derives each from the instance's PrefabInstance and the object it comes
// from in the template, (instance ^ source) & 0x7FFFFFFFFFFFFFFF. An instance
// is renumbered through its PrefabInstance, and the "stripped" documents that
// stand for its objects get the IDs derived from the new one.
internal static class StableFileIds
{
	private const long Mask = 0x7FFFFFFFFFFFFFFF;
	private const string Separator = "--- !u!";
	private const string LocalReference = "{fileID: ";

	// objects: every object of the file that is not part of a nested instance,
	// with its key; instances: the root GameObject of every nested instance,
	// with its key. Anything else in the file is an error.
	public static void Renumber(string path, List<(Object Object, string Key)> objects, List<(GameObject Root, string Key)> instances)
	{
		string text = File.ReadAllText(path).Replace("\r\n", "\n");
		int first = text.IndexOf("\n" + Separator, StringComparison.Ordinal);
		Require(first >= 0, path + " has no objects.");
		string head = text.Substring(0, first + 1);
		List<Document> documents = text.Substring(first + 1).Split(new[] { "\n" + Separator }, StringSplitOptions.None)
			.Select((part, i) => Document.Parse(i == 0 ? part : Separator + part, path)).ToList();
		Dictionary<long, Document> byId = documents.ToDictionary(d => d.Id);

		var ids = new Dictionary<long, long>();
		var keys = new HashSet<string>(StringComparer.Ordinal);
		void Assign(long id, string key)
		{
			Require(keys.Add(key), $"{path}: two objects have the key {key}.");
			Require(!ids.ContainsKey(id), $"{path}: object {id} has two keys.");
			ids[id] = Id(key);
		}
		foreach ((Object obj, string key) in objects)
		{
			long id = LocalId(obj, path);
			Require(byId.TryGetValue(id, out Document document) && !document.Stripped, $"{path}: {key} is not an object of the file.");
			Assign(id, key);
		}
		foreach ((GameObject root, string key) in instances)
		{
			long id = LocalId(root, path);
			Require(byId.TryGetValue(id, out Document stripped) && stripped.Stripped, $"{path}: {key} is not the root of a nested instance.");
			Require(byId.TryGetValue(stripped.PrefabInstance, out Document instance) && instance.ClassId == 1001, $"{path}: {key} has no PrefabInstance.");
			if (!ids.ContainsKey(instance.Id))
			{
				Assign(instance.Id, key);
			}
		}
		foreach (Document document in documents.Where(d => d.Stripped))
		{
			Require(ids.TryGetValue(document.PrefabInstance, out long instance), $"{path}: object {document.Id} belongs to a nested instance without a key.");
			ids[document.Id] = (instance ^ document.Source) & Mask;
		}
		Document unkeyed = documents.FirstOrDefault(d => !ids.ContainsKey(d.Id));
		Require(unkeyed == null, $"{path}: object {unkeyed?.Id} (class {unkeyed?.ClassId}) has no key.");
		Require(ids.Values.Distinct().Count() == ids.Count, $"{path}: two objects would get the same file ID.");

		var output = new StringBuilder(head);
		foreach (Document document in documents.OrderBy(d => ids[d.Id]))
		{
			output.Append(document.Write(ids, path));
		}
		File.WriteAllText(path, output.ToString());
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
		// Unity's own writer then puts the file in its order and format.
		AssetDatabase.ForceReserializeAssets(new[] { path });
	}

	private static long LocalId(Object obj, string path)
	{
		long id = 0;
		Require(obj != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string _, out id), $"{path}: an object to renumber is not in the file.");
		return id;
	}

	// A file ID from a key: the first 63 bits of its SHA-256.
	private static long Id(string key)
	{
		using (SHA256 sha = SHA256.Create())
		{
			long id = BitConverter.ToInt64(sha.ComputeHash(Encoding.UTF8.GetBytes(key)), 0) & Mask;
			return id == 0 ? 1 : id;
		}
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException("StableFileIds: " + message);
		}
	}

	private sealed class Document
	{
		public int ClassId;
		public long Id;
		public bool Stripped;
		public long PrefabInstance;
		public long Source;
		private string m_body;

		// "--- !u!<class> &<id>[ stripped]" and the document's lines.
		public static Document Parse(string text, string path)
		{
			int end = text.IndexOf('\n');
			string header = end < 0 ? text : text.Substring(0, end);
			string[] parts = header.Substring(Separator.Length).Split(' ');
			Require(parts.Length >= 2 && parts[1].StartsWith("&", StringComparison.Ordinal), $"{path}: unexpected document header {header}.");
			var document = new Document
			{
				ClassId = int.Parse(parts[0], CultureInfo.InvariantCulture),
				Id = long.Parse(parts[1].Substring(1), CultureInfo.InvariantCulture),
				Stripped = parts.Length == 3 && parts[2] == "stripped",
				m_body = end < 0 ? string.Empty : text.Substring(end + 1),
			};
			Require(parts.Length == 2 || document.Stripped, $"{path}: unexpected document header {header}.");
			if (document.Stripped)
			{
				document.Source = Field(document.m_body, "m_CorrespondingSourceObject", path);
				document.PrefabInstance = Field(document.m_body, "m_PrefabInstance", path);
			}
			return document;
		}

		// The file ID of "  <name>: {fileID: <id>...}" in the body.
		private static long Field(string body, string name, string path)
		{
			string marker = "  " + name + ": " + LocalReference;
			int start = body.IndexOf(marker, StringComparison.Ordinal);
			Require(start >= 0, $"{path}: a stripped object has no {name}.");
			start += marker.Length;
			int end = start;
			while (end < body.Length && (char.IsDigit(body[end]) || body[end] == '-'))
			{
				end++;
			}
			return long.Parse(body.Substring(start, end - start), CultureInfo.InvariantCulture);
		}

		// The document with its new ID and every reference to an object of the
		// file ("{fileID: <id>}", no guid) renumbered.
		public string Write(Dictionary<long, long> ids, string path)
		{
			var body = new StringBuilder();
			int at = 0;
			while (true)
			{
				int start = m_body.IndexOf(LocalReference, at, StringComparison.Ordinal);
				if (start < 0)
				{
					body.Append(m_body, at, m_body.Length - at);
					break;
				}
				int digits = start + LocalReference.Length;
				int end = digits;
				while (end < m_body.Length && (char.IsDigit(m_body[end]) || m_body[end] == '-'))
				{
					end++;
				}
				body.Append(m_body, at, digits - at);
				long id = long.Parse(m_body.Substring(digits, end - digits), CultureInfo.InvariantCulture);
				if (end < m_body.Length && m_body[end] == '}' && id != 0)
				{
					Require(ids.TryGetValue(id, out long renumbered), $"{path}: object {Id} refers to {id}, which is not in the file.");
					body.Append(renumbered.ToString(CultureInfo.InvariantCulture));
				}
				else
				{
					body.Append(m_body, digits, end - digits);
				}
				at = end;
			}
			string text = body.ToString();
			return $"{Separator}{ClassId.ToString(CultureInfo.InvariantCulture)} &{ids[Id].ToString(CultureInfo.InvariantCulture)}{(Stripped ? " stripped" : string.Empty)}\n{text}{(text.EndsWith("\n", StringComparison.Ordinal) ? string.Empty : "\n")}";
		}
	}
}
