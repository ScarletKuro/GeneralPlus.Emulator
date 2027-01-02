// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>The device profiles a dialog lists, and those of them the player searches for.</summary>
public sealed class ProfileList
{
    // A shorter list is read at once.
    private const int FewProfiles = 8;

    /// <summary>A list of <paramref name="offered"/>, in the order every frontend shows: imported ones first, then by name.</summary>
    public ProfileList(IEnumerable<ProfileChoice> offered)
    {
        Offered =
        [
            .. offered
                .OrderByDescending(choice => choice.Controls.Imported)
                .ThenBy(choice => choice.Controls.Name, StringComparer.CurrentCultureIgnoreCase)
        ];
    }

    /// <summary>All profiles of the list.</summary>
    public IReadOnlyList<ProfileChoice> Offered { get; }

    /// <summary>Whether the list is long enough to search in.</summary>
    public bool Searchable => Offered.Count > FewProfiles;

    /// <summary>What the player looks for: words in a profile's name or ID.</summary>
    public string Search { get; set; } = "";

    /// <summary>The profiles that match the search.</summary>
    public IEnumerable<ProfileChoice> Found
    {
        get
        {
            string[] words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return Offered.Where(choice => words.All(word => choice.Controls.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || choice.Controls.Definition.Id.Contains(word, StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>Whether the search leaves a profile in view.</summary>
    public bool Shows(string id) => Found.Any(choice => choice.Controls.Id == id);
}
