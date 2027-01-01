namespace CatToolBox.Core.Photos;

public sealed record GroupInput(string Path, DateTime CapturedLocal, bool DateUncertain, string Camera, double? Sharpness, bool Pending = false, bool Chosen = false);

/// <summary><paramref name="Suggested"/>: the sharpest shot, null when none could be scored.
/// <paramref name="Chosen"/>: the ones ticked to keep. <paramref name="Taken"/>: when the first shot was taken.</summary>
public sealed record PhotoGroup(IReadOnlyList<string> Paths, string? Suggested, IReadOnlySet<string> Blurry,
    IReadOnlySet<string> Chosen, DateTime Taken);

/// <summary>Bursts by time: one camera, each shot close enough to the one before. Two shots at least,
/// except a shot still marked for removal (its removal failed): that one is shown alone, so it can be retried.</summary>
public static class BurstGrouper
{
    public static IReadOnlyList<PhotoGroup> Group(IEnumerable<GroupInput> shots, PhotoSettings settings)
    {
        var gap = TimeSpan.FromSeconds(settings.BurstSeconds);
        var bursts = new List<List<GroupInput>>();
        foreach (var camera in shots.Where(s => !s.DateUncertain).GroupBy(s => s.Camera))
        {
            List<GroupInput>? burst = null;
            foreach (var shot in camera.OrderBy(s => s.CapturedLocal).ThenBy(s => s.Path, StringComparer.OrdinalIgnoreCase))
            {
                if (burst is null || shot.CapturedLocal - burst[^1].CapturedLocal > gap)
                    bursts.Add(burst = []);
                burst.Add(shot);
            }
        }

        return bursts.Where(b => b.Count > 1 || b[0].Pending).OrderBy(b => b[0].CapturedLocal).Select(b =>
        {
            var best = b.Where(s => s.Sharpness is not null).MaxBy(s => s.Sharpness);
            var limit = (best?.Sharpness ?? 0) * settings.BlurRatioPercent / 100;
            return new PhotoGroup(
                b.Select(s => s.Path).ToList(),
                best?.Path,
                b.Where(s => s.Sharpness < limit).Select(s => s.Path).ToHashSet(),
                b.Where(s => s.Chosen).Select(s => s.Path).ToHashSet(),
                b[0].CapturedLocal);
        }).ToList();
    }
}
