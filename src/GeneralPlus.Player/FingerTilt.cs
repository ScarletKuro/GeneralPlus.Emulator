// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;

namespace GeneralPlus.Player;

/// <summary>
/// How a finger leans a soft pad with a contact under each side. Pressing the middle closes
/// all four; pressing nearer a side leans it there; rubbing leans it the way the finger moves,
/// wherever on the pad that is.
/// </summary>
internal sealed class FingerTilt
{
    // How far the finger moves the surface before it slides over it instead, and how far it
    // must lean to close only the contacts on that side.
    private const double Travel = 8;
    private const double LeanDistance = 3;
    // The tangent of 22.5 degrees: a lean within this of an axis closes that one contact.
    private const double Diagonal = 0.4142;
    private Point _anchor;

    /// <summary>The lean, from -1 to 1 each way.</summary>
    public Vector Lean { get; private set; }

    /// <summary>The contacts closed: bits 0 to 3 for left, right, up and down.</summary>
    public int Contacts { get; private set; }

    /// <summary>Put the finger down at a point from the middle of a pad reaching <paramref name="reach"/> to its sides.</summary>
    public void Press(Point point, double reach)
    {
        double scale = Travel / Math.Max(reach, Length(point));
        _anchor = point - ((Vector)point * scale);
        Contacts = 15;
        Move(point);
    }

    /// <summary>Move the finger to a point from the middle of the pad.</summary>
    public void Move(Point point)
    {
        Vector lean = point - _anchor;
        double distance = lean.Length;
        if (distance > Travel)
        {
            lean *= Travel / distance;
            _anchor = point - lean;
        }
        // Between two strokes the pad stays as it was, so turning round presses nothing extra.
        if (distance >= LeanDistance)
        {
            Contacts = ContactsOf(lean);
        }
        Lean = lean / Travel;
    }

    /// <summary>Lift the finger.</summary>
    public void Release()
    {
        Contacts = 0;
        Lean = default;
    }

    // The contacts closed by a lean: one, or two between them.
    private static int ContactsOf(Vector lean)
    {
        int contacts = 0;
        if (Math.Abs(lean.X) > Diagonal * Math.Abs(lean.Y))
        {
            contacts |= lean.X < 0 ? 1 : 2;
        }
        if (Math.Abs(lean.Y) > Diagonal * Math.Abs(lean.X))
        {
            contacts |= lean.Y < 0 ? 4 : 8;
        }
        return contacts;
    }

    private static double Length(Point point) => ((Vector)point).Length;
}
