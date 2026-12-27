// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.Debug;

internal sealed partial class DebugText
{
    private const int ListedReferences = 100;

    public string References(uint target, CrossReferences references)
    {
        var text = new StringBuilder("possible references to ").Append(labels.Data(target));
        text.Append(CultureInfo.InvariantCulture, $": {references.Found.Count}");
        foreach (CrossReference reference in references.Found.OrderBy(reference => reference.Kind).Take(ListedReferences))
        {
            string kind = reference.Kind.ToString().ToLowerInvariant();
            text.Append(CultureInfo.InvariantCulture, $"\n  {kind,-6} {labels.Code(reference.Instruction.Address)}  {reference.Instruction.Text}");
        }
        if (references.Found.Count > ListedReferences)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n  and {references.Found.Count - ListedReferences} more");
        }
        if (references.Unlikely > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n{references.Unlikely} more look like data");
        }
        return text.ToString();
    }
}
