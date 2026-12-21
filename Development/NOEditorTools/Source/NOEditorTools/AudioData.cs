using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace NOEditorTools;

public static class AudioData
{
	public static string PackName(string mission)
	{
		string text = new string((mission ?? "").ToCharArray());
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			text = text.Replace(oldChar, '_');
		}
		text = text.Trim().TrimEnd('.');
		if (text.Length > 55)
		{
			text = text.Substring(0, 55);
		}
		if (text.Length == 0)
		{
			text = "Mission";
		}
		using SHA256 sHA = SHA256.Create();
		byte[] array = sHA.ComputeHash(Encoding.UTF8.GetBytes(mission ?? ""));
		return text + "-" + BitConverter.ToString(array, 0, 6).Replace("-", "").ToLowerInvariant();
	}

	public static string ResolveFile(string root, string relative)
	{
		if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0)
		{
			throw new InvalidDataException("Audio paths must be relative to the mission audio pack.");
		}
		string text = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string fullPath = Path.GetFullPath(Path.Combine(text, relative));
		if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Audio file leaves the mission audio pack.");
		}
		string text2 = Path.GetExtension(fullPath).ToLowerInvariant();
		if (text2 != ".wav" && text2 != ".ogg" && text2 != ".mp3")
		{
			throw new InvalidDataException("Use WAV, OGG or MP3 audio.");
		}
		return fullPath;
	}

	public static string ResolvePack(string packsRoot, string pack)
	{
		if (string.IsNullOrWhiteSpace(pack) || pack == "." || pack == ".." || pack.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || pack.Contains("/") || pack.Contains("\\"))
		{
			throw new InvalidDataException("An audio pack must be a single folder name inside Packs.");
		}
		string text = Path.GetFullPath(packsRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string fullPath = Path.GetFullPath(Path.Combine(text, pack));
		if (!fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Invalid audio pack.");
		}
		return fullPath;
	}

	public static bool ValidVolume(float volume)
	{
		if (!float.IsNaN(volume) && !float.IsInfinity(volume) && volume >= 0f)
		{
			return volume <= 2f;
		}
		return false;
	}
}
