// Effective-date habit definitions are retained inside the existing owner-scoped monthly JSON.
// Daily records keep their stable habit identity; version selection never rewrites past values.
using System.Text.Json;
using Planner.DataAccess.Contracts.Habits;

namespace Planner.Business.Services;

/// <summary>Pure monthly habit history and retirement rules shared by reads, recording and evaluation.</summary>
public static class HabitTimeline
{
    /// <summary>Returns the definition applicable to a date, or null outside its tracked interval.</summary>
    public static HabitDefinition? At(HabitDefinition habit, DateOnly date)
    {
        if (habit.EffectiveFrom > date || habit.RetiredFrom <= date) return null;
        var version = habit.Versions.Where(v => v.From <= date).OrderByDescending(v => v.From).FirstOrDefault();
        return version is null ? habit : new HabitDefinition { Id = habit.Id, Title = version.Title, Kind = version.Kind,
            Match = version.Match, Dependencies = version.Dependencies, EffectiveFrom = habit.EffectiveFrom, RetiredFrom = habit.RetiredFrom };
    }

    // A correction can extend a newly added habit within its own book. Never move a
    // type replacement into its predecessor's history or activate a planned habit early.
    public static HabitDefinition? ForRecord(HabitDefinition habit, DateOnly date, DateOnly today)
    {
        if (date < today.AddDays(-5) || date > today) return null;
        if (habit.EffectiveFrom is not DateOnly start || date >= start) return At(habit,date);
        if (start > today || habit.ReplacesHabitId.HasValue || habit.RetiredFrom <= today) return null;
        return At(habit,start);
    }

    public static void ExtendTo(HabitDefinition habit, DateOnly date)
    {
        if (habit.EffectiveFrom is not DateOnly start || date >= start) return;
        habit.EffectiveFrom = date;
        // Retain the earliest meaning, even if a later revision has a different title or conditions.
        habit.Versions = habit.Versions.Select(v=>v.From == start ? v with { From=date } : v).ToList();
    }

    /// <summary>Stages definitions from one date while preserving earlier meanings and removed rows' history.</summary>
    public static List<HabitDefinition> Apply(HabitBook? previous, List<HabitDefinition> proposed, DateOnly month, DateOnly from, DateOnly today)
    {
        var end = month.AddMonths(1).AddDays(-1);
        if (from < today || from < month || from > end) throw new ArgumentException("Habit changes must start today or on a future date in this month.");
        if (proposed.Count > 128 || proposed.Any(h => h is null || h.Id == Guid.Empty) || proposed.Select(h => h.Id).Distinct().Count() != proposed.Count)
            throw new ArgumentException("Choose distinct habits; this month can retain up to 128 historical definitions.");
        var result = new List<HabitDefinition>();
        foreach (var requested in proposed)
        {
            var original = previous?.Definitions.SingleOrDefault(h => h.Id == requested.Id);
            if (original is null)
            {
                var added = Copy(requested); added.EffectiveFrom = from; added.RetiredFrom = null; added.Versions = [];
                added.ReplacesHabitId=null;added.ReplacementPreviousRetiredFrom=null;
                result.Add(added); continue;
            }
            var current = Copy(original);
            if (Meaning(original) == Meaning(requested))
            {
                if (original.RetiredFrom > today && requested.RetiredFrom is null) current.RetiredFrom = null;
                result.Add(current); continue;
            }
            if (original.RetiredFrom <= today) throw new ArgumentException("This habit has retired. Add a new habit to resume tracking.");
            if(original.EffectiveFrom>from)throw new ArgumentException("This habit starts later. Change it from its planned start date or a later date.");
            if(original.RetiredFrom is DateOnly retirement&&from>=retirement)throw new ArgumentException("Cancel the planned retirement or type change before editing this habit from that date.");
            var meaning = At(original, from) ?? original;
            if (requested.Kind != meaning.Kind)
            {
                current.RetiredFrom = from; result.Add(current);
                var replacement = Copy(requested); replacement.Id = Guid.NewGuid(); replacement.EffectiveFrom = from;
                replacement.ReplacesHabitId=original.Id;replacement.ReplacementPreviousRetiredFrom=original.RetiredFrom;
                replacement.RetiredFrom = null; replacement.Versions = []; result.Add(replacement); continue;
            }
            // Client-supplied history is never accepted as authoritative. Only the edited meaning
            // and explicitly cancelled future retirement are applied to the server's known timeline.
            if (original.RetiredFrom > today && requested.RetiredFrom is null) current.RetiredFrom = null;
            var next = new HabitDefinitionVersion(from, requested.Title?.Trim() ?? "", requested.Kind, requested.Match, requested.Dependencies);
            if (Meaning(meaning) != Meaning(requested))
            {
                if (current.Versions.Count == 0)
                    current.Versions.Add(new(original.EffectiveFrom ?? month, original.Title, original.Kind, original.Match, original.Dependencies));
                current.Versions.RemoveAll(v => v.From == from);
                current.Versions.Add(next); current.Versions = current.Versions.OrderBy(v => v.From).ToList();
                var last = current.Versions.Last(); current.Title = last.Title; current.Kind = last.Kind;
                current.Match = last.Match; current.Dependencies = last.Dependencies;
            }
            result.Add(current);
        }
        foreach (var old in previous?.Definitions ?? [])
            if (proposed.All(h => h.Id != old.Id)) {
                if(old.EffectiveFrom>from)
                    throw new ArgumentException($"Choose a retirement date on or after {old.EffectiveFrom:dd MMM yyyy} for {old.Title}.");
                var retired = Copy(old); retired.RetiredFrom = old.RetiredFrom <= today ? old.RetiredFrom : from; result.Add(retired);
            }
        if (result.Count > 128) throw new ArgumentException("This month already retains 128 habit definitions.");
        return result;
    }

    /// <summary>Copies only habits active at the source month's end; future target history starts independently.</summary>
    public static List<HabitDefinition> Setup(HabitBook book) => book.Definitions
        .Select(h => book.Month is DateOnly month ? At(h, month.AddMonths(1).AddDays(-1)) : h)
        .Where(h => h is not null).Select(h => { var copy = Copy(h!); copy.EffectiveFrom = null; copy.RetiredFrom = null; copy.Versions = []; copy.ReplacesHabitId=null;copy.ReplacementPreviousRetiredFrom=null;return copy; }).ToList();

    // Older definitions still present in a book may be reused explicitly. The
    // final active definition remains the default, regardless of how many logs exist.
    public static List<HabitDefinition> Earlier(HabitBook book)
    {
        if (book.Month is not DateOnly month) return [];
        var end=month.AddMonths(1);
        return book.Definitions.Where(h=>h.RetiredFrom>month && h.RetiredFrom<end &&
                !book.Definitions.Any(next=>next.ReplacesHabitId==h.Id))
            .Select(h=>At(h,h.RetiredFrom!.Value.AddDays(-1)))
            .OfType<HabitDefinition>().ToList();
    }

    /// <summary>Cancels one future definition revision; already-effective meanings cannot be removed.</summary>
    public static List<HabitDefinition> CancelVersion(HabitBook previous, Guid habitId, DateOnly from, DateOnly today)
    {
        if (from <= today) throw new ArgumentException("Only a future habit change can be cancelled.");
        var definitions = previous.Definitions.Select(Copy).ToList();
        var habit = definitions.SingleOrDefault(h => h.Id == habitId) ?? throw new ArgumentException("Choose an existing habit.");
        void RemoveReplacement(HabitDefinition removed){
            foreach(var child in definitions.Where(h=>h.ReplacesHabitId==removed.Id&&h.EffectiveFrom==from).ToArray())RemoveReplacement(child);
            definitions.Remove(removed);
        }
        var paired=definitions.SingleOrDefault(h=>h.ReplacesHabitId==habitId&&h.EffectiveFrom==from);
        if(habit.RetiredFrom==from&&paired is not null){habit.RetiredFrom=paired.ReplacementPreviousRetiredFrom;RemoveReplacement(paired);return definitions;}
        if(habit.EffectiveFrom==from){
            if(previous.Records.Any(r=>r.HabitId==habitId))throw new ArgumentException("A recorded habit cannot be cancelled as a future addition.");
            if(habit.ReplacesHabitId is Guid priorId){var prior=definitions.Single(h=>h.Id==priorId);if(prior.RetiredFrom==from)prior.RetiredFrom=habit.ReplacementPreviousRetiredFrom;}
            RemoveReplacement(habit);return definitions;
        }
        if(habit.RetiredFrom==from){
            var replacement=definitions.SingleOrDefault(h=>h.ReplacesHabitId==habitId&&h.EffectiveFrom==from);
            habit.RetiredFrom=replacement?.ReplacementPreviousRetiredFrom;
            if(replacement is not null)definitions.Remove(replacement);
            return definitions;
        }
        if (habit.Versions.Count < 2 || habit.Versions.RemoveAll(v => v.From == from) != 1)
            throw new ArgumentException("This future definition change is no longer available.");
        var last = habit.Versions.OrderBy(v => v.From).Last();
        habit.Title = last.Title; habit.Kind = last.Kind; habit.Match = last.Match; habit.Dependencies = last.Dependencies;
        return definitions;
    }

    /// <summary>Identifies data or relationships that must survive removal of a habit.</summary>
    public static string? DeletionBlock(HabitBook book, HabitDefinition habit)
    {
        if (book.Records.Any(r => r.HabitId == habit.Id))
            return "This habit has recorded results. Retire it to keep its history.";
        if (habit.ReplacesHabitId.HasValue || book.Definitions.Any(other => other.ReplacesHabitId == habit.Id))
            return "This habit is linked to a habit type change.";
        var dependant = book.Definitions.FirstOrDefault(other =>
            other.Dependencies.Concat(other.Versions.SelectMany(v => v.Dependencies)).Any(d => d.HabitId == habit.Id));
        return dependant is null ? null : $"The habit {dependant.Title} depends on this habit.";
    }

    /// <summary>Checks eligibility inside the same locked transaction used to log the first result.</summary>
    public static List<HabitDefinition> DeleteUnused(HabitBook book, Guid id)
    {
        var habit = book.Definitions.SingleOrDefault(h => h.Id == id) ?? throw new ArgumentException("Choose an existing habit.");
        if (book.Month is null) throw new ArgumentException("Choose a habit from a monthly tracker.");
        if (DeletionBlock(book, habit) is string reason) throw new ArgumentException(reason);
        return book.Definitions.Where(h => h.Id != id).Select(Copy).ToList();
    }

    private static string Meaning(HabitDefinition h) => JsonSerializer.Serialize(new { h.Title, h.Kind, h.Match, h.Dependencies });
    private static HabitDefinition Copy(HabitDefinition h) => JsonSerializer.Deserialize<HabitDefinition>(JsonSerializer.Serialize(h))!;
}
