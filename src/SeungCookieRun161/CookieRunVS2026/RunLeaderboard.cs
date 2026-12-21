using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CookieRunVS2026;

internal sealed class RunLeaderboard(string filePath)
{
	internal static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

	internal static RunLeaderboard ForCurrentUser()
	{
		return new RunLeaderboard(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeungCookieRun", "leaderboard.json"));
	}

	internal Task<RankedRun[]> LoadAsync()
	{
		return Task.Run(() => Rank(Read()));
	}

	internal Task<RankedRun[]> SaveAsync(RankedRun run)
	{
		return Task.Run(() => Save(run));
	}

	internal Task ResetAsync()
	{
		return Task.Run(() =>
		{
			using (AcquireWriteLock())
			{
				Write(Array.Empty<RankedRun>());
			}
		});
	}

	internal static string NormalizeName(string name)
	{
		return name.Trim().Normalize(NormalizationForm.FormC);
	}

	private RankedRun[] Read()
	{
		try
		{
			using FileStream utf8Json = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
			return JsonSerializer.Deserialize<RankedRun[]>(utf8Json) ?? Array.Empty<RankedRun>();
		}
		catch (FileNotFoundException)
		{
			return Array.Empty<RankedRun>();
		}
		catch (DirectoryNotFoundException)
		{
			return Array.Empty<RankedRun>();
		}
	}

	private RankedRun[] Save(RankedRun run)
	{
		using (AcquireWriteLock())
		{
			RankedRun[] array = Rank(Read().Append(run));
			Write(array);
			return array;
		}
	}

	private void Write(RankedRun[] ranked)
	{
		string text = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				JsonSerializer.Serialize(fileStream, ranked);
				fileStream.Flush(flushToDisk: true);
			}
			File.Move(text, filePath, overwrite: true);
		}
		finally
		{
			if (AssetImages.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	private FileStream AcquireWriteLock()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(filePath));
		int num = 0;
		bool flag = default;
		while (true)
		{
			try
			{
				return new FileStream(filePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
			}
			catch (IOException ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				flag = num < 40;
				if (flag)
				{
					flag = (uint)((ex.HResult & 0xFFFF) - 32) <= 1u;
				}
				return flag;
			}).Invoke())
			{
				Thread.Sleep(25);
			}
			num++;
		}
	}

	private static RankedRun[] Rank(IEnumerable<RankedRun> entries)
	{
		return (from run in entries
			where run != null && run.Round > 0 && run.Centiseconds >= 0 && !string.IsNullOrWhiteSpace(run.Name)
			orderby run.Cleared descending, (!run.Cleared) ? run.Round : 0 descending, (!run.Cleared) ? (-run.Centiseconds) : run.Centiseconds
			select run).ThenBy((RankedRun run) => run.Name, NameComparer).DistinctBy((RankedRun run) => run.Name, NameComparer).ToArray();
	}
}
