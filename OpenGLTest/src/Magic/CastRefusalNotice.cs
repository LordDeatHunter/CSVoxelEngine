using VoxelEngine.UI.Hud;

namespace VoxelEngine.Magic;

/// <summary>
/// Why a cast the local player asked for did not start, told once per hold of the button on the HUD's toast line: no
/// mana, too little health for a spell paid in blood, a circle the staff cannot cast, or a spell table under the
/// crosshair taking the click. A held button repeats its click many times a second; only the first refusal of a hold
/// is told, and letting go (<see cref="ButtonUp"/>) lets the next one be. GL-free; the local player's only (a server
/// tells nobody: the client judges the same verdict from its mirror of the pool).
/// </summary>
internal sealed class CastRefusalNotice
{
    /// <summary>The line for a hold that swept onto a spell table, which takes the click from the staff.</summary>
    public const string SpellTableText = "The spell table takes the click: look away from it to cast.";

    private bool _told;

    /// <summary>The line for a refused <paramref name="verdict"/>, or null when it needs no words (a cast, a
    /// cooldown between casts, no staff in hand).</summary>
    public static string? TextOf(CastVerdict verdict) => verdict switch
    {
        CastVerdict.NoMana => "Not enough mana to cast it.",
        CastVerdict.NoHealth => "It would take your last health.",
        CastVerdict.InvalidRecipe => "This staff cannot cast that circle.",
        _ => null,
    };

    /// <summary>A cast was judged <paramref name="verdict"/>: a refusal with words shows them on
    /// <paramref name="toast"/>, unless this hold was already told. Returns whether it showed a line.</summary>
    public bool Refused(CastVerdict verdict, HudToast toast) => TextOf(verdict) is { } text && Tell(text, toast);

    /// <summary>Shows <paramref name="text"/> on <paramref name="toast"/> unless this hold was already told; returns
    /// whether it did.</summary>
    public bool Tell(string text, HudToast toast)
    {
        if (_told) return false;
        _told = true;
        toast.Show(text);
        return true;
    }

    /// <summary>The button was let go: the next hold may be told again.</summary>
    public void ButtonUp() => _told = false;
}
