using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;

namespace GuildWarsCompanion.Blish;

/// <summary>
/// The objective chosen on the phone, on the game's screen: its name, how far it is over the
/// ground, and how far up or down. The trail in the world says which way; this says how much
/// further, which the world cannot. Under that, where the phone knows them, how far along the
/// collection is and how to get to this entry of it, and beside it a button to skip the entry.
///
/// One control that paints itself rather than a panel of labels: the arrow is drawn, since Blish
/// HUD's fonts have no arrows, and the card sizes itself to what it says.
///
/// Dragged by the player to wherever their interface leaves room; <see cref="Dropped"/> says where.
/// </summary>
internal sealed class ObjectiveCard : Control
{
    private static readonly Color Brass = new Color(201, 162, 39);
    private static readonly Color Glint = new Color(255, 221, 120);
    private static readonly Color Vellum = new Color(236, 228, 210);

    private const int Edge = 3;
    private const int PadX = 12;
    private const int PadY = 7;
    private const int Gap = 3;
    /// <summary>The arrow's width in pixels; it is half as tall, plus one. Sized to sit beside the
    /// distance as its equal, not as a footnote to it.</summary>
    private const int Arrow = 15;
    private const int MinWidth = 150;

    /// <summary>The widest a line of the hint may be, and how many there may be. Together about
    /// four hundred characters, which is all of nearly every hint and still a corner of the
    /// screen.</summary>
    private const int HintWidth = 340;
    private const int HintLines = 8;

    private const int ButtonPadX = 8;
    private const int ButtonGap = 16;

    private readonly BitmapFont _nameFont = GameService.Content.DefaultFont16;
    private readonly BitmapFont _climbFont =
        GameService.Content.GetFont(ContentService.FontFace.Menomonia, ContentService.FontSize.Size18, ContentService.FontStyle.Regular);
    private readonly BitmapFont _figureFont =
        GameService.Content.GetFont(ContentService.FontFace.Menomonia, ContentService.FontSize.Size20, ContentService.FontStyle.Regular);

    private readonly BitmapFont _smallFont = GameService.Content.DefaultFont14;

    private string _progress = string.Empty;
    private string _hint = string.Empty;
    private IReadOnlyList<string> _hintLines = Array.Empty<string>();
    private SkipState? _skip;

    /// <summary>Where SKIP is on the card; empty while there is none to press.</summary>
    private Rectangle _button;

    /// <summary>Whether the mouse went down on it, so that a drag ending there is no press.</summary>
    private bool _held;

    /// <summary>Raised when SKIP is pressed.</summary>
    public event Action? SkipPressed;

    private string _name = string.Empty;
    private string _figure = string.Empty;
    private string _climb = string.Empty;
    private int _climbWay;
    private bool _quiet;

    /// <summary>Where the grab started, against the card's corner; null when not being dragged.</summary>
    private Point? _grab;

    /// <summary>Where the card was when it was grabbed.</summary>
    private Point _from;

    /// <summary>Raised once a drag ends, with where the card now is.</summary>
    public event Action<Point>? Dropped;

    public ObjectiveCard()
    {
        ClipsBounds = false;
        GameService.Input.Mouse.LeftMouseButtonReleased += OnReleased;
        Resize();
    }

    /// <summary>What the card says: the objective, the figure under it, and how far up or down.</summary>
    /// <param name="figure">The distance, or a word in its place: arrived, on another map.</param>
    /// <param name="climb">Whole metres up, negative down; null for level or unknown.</param>
    /// <param name="quiet">Said in the dimmer colour: nothing to walk towards from here.</param>
    /// <param name="progress">How far along what it belongs to is, in the phone's words.</param>
    /// <param name="hint">How to get to it.</param>
    /// <param name="skip">What SKIP says, or null for no button.</param>
    public void Say(
        string? name, string figure, int? climb, bool quiet, string? progress = null, string? hint = null,
        SkipState? skip = null)
    {
        var climbText = climb is { } c ? CardText.ClimbText(c) : string.Empty;
        var way = climb is { } d ? Math.Sign(d) : 0;
        name ??= string.Empty;
        progress ??= string.Empty;
        hint ??= string.Empty;

        if (name == _name && figure == _figure && climbText == _climb && way == _climbWay && quiet == _quiet &&
            progress == _progress && hint == _hint && skip == _skip) return;

        // Broken only when it changes: the figure does ten times a second, and the hint never
        // while walking towards one entry.
        if (hint != _hint || skip != _skip)
            _hintLines = CardText.Hint(
                skip == SkipState.Unanswered ? Words.SkipUnanswered : hint, HintWidth, HintLines, Wide);

        _progress = progress;
        _hint = hint;
        _skip = skip;

        _name = name;
        _figure = figure;
        _climb = climbText;
        _climbWay = way;
        _quiet = quiet;

        Resize();
    }

    private void Resize()
    {
        var nameWidth = _name.Length == 0 ? 0 : (int)Math.Ceiling(_nameFont.MeasureString(_name).Width);
        var figureWidth = (int)Math.Ceiling(_figureFont.MeasureString(_figure).Width);
        var climbWidth = _climb.Length == 0 ? 0 : Gap * 4 + Arrow + Gap * 2 + (int)Math.Ceiling(_climbFont.MeasureString(_climb).Width);

        var nameHeight = _name.Length == 0 ? 0 : _nameFont.LineHeight + Gap;

        // Sized for the longer of its two words, so the card does not jump when it is pressed.
        var buttonWidth = _skip is null ? 0 : (int)Math.Ceiling(Wide(Words.Skip)) + ButtonPadX * 2;
        var figureRow = figureWidth + climbWidth + (buttonWidth == 0 ? 0 : ButtonGap + buttonWidth);

        var text = Math.Max(Math.Max(nameWidth, figureRow), (int)Math.Ceiling(
            _hintLines.Select(Wide).Concat(new[] { Wide(_progress) }).Max()));

        var small = (_progress.Length == 0 ? 0 : 1) + _hintLines.Count;

        Size = new Point(
            Math.Max(MinWidth, Edge + PadX * 2 + text),
            PadY * 2 + nameHeight + _figureFont.LineHeight + (small == 0 ? 0 : Gap + small * _smallFont.LineHeight));

        _button = buttonWidth == 0
            ? Rectangle.Empty
            : new Rectangle(Width - PadX - buttonWidth, PadY + nameHeight, buttonWidth, _figureFont.LineHeight);
    }

    private double Wide(string text) => text.Length == 0 ? 0 : _smallFont.MeasureString(text).Width;

    /// <summary>Where the mouse is, on the card.</summary>
    private Point Pointer => GameService.Input.Mouse.Position - Location;

    protected override void OnLeftMouseButtonPressed(MouseEventArgs e)
    {
        if (_button.Contains(Pointer)) _held = true;
        else
        {
            _grab = Pointer;
            _from = Location;
        }

        base.OnLeftMouseButtonPressed(e);
    }

    /// <summary>
    /// The button let go, anywhere on the screen.
    ///
    /// From Blish HUD's own event and not from the state of the mouse: Blish HUD keeps a press on a
    /// control from Windows so that the game does not get it too, and the button then never reads
    /// as down. Asking for that state ended every drag on the frame it began.
    /// </summary>
    private void OnReleased(object? sender, MouseEventArgs e)
    {
        if (_held && _button.Contains(Pointer)) SkipPressed?.Invoke();
        _held = false;

        if (_grab is null) return;
        _grab = null;

        // A click is not a move, and must not pin the card where it first appeared.
        if (Location != _from) Dropped?.Invoke(Location);
    }

    protected override void DisposeControl()
    {
        GameService.Input.Mouse.LeftMouseButtonReleased -= OnReleased;
        base.DisposeControl();
    }

    /// <summary>Follows the mouse while the button is held. Called every frame by the module.</summary>
    public void Drag()
    {
        if (_grab is not { } grab) return;

        Location = Keep(GameService.Input.Mouse.Position - grab);
    }

    /// <summary>A place on the screen with the whole card on it.</summary>
    public Point Keep(Point at)
    {
        var screen = GameService.Graphics.SpriteScreen.Size;

        return new Point(
            MathHelper.Clamp(at.X, 0, Math.Max(0, screen.X - Width)),
            MathHelper.Clamp(at.Y, 0, Math.Max(0, screen.Y - Height)));
    }

    protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
    {
        var pixel = ContentService.Textures.Pixel;

        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(0, 0, Width, Height), Color.Black * 0.6f);
        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(0, 0, Edge, Height), Brass);

        var x = Edge + PadX;
        var y = PadY;

        if (_name.Length > 0)
        {
            spriteBatch.DrawStringOnCtrl(this, _name, _nameFont,
                new Rectangle(x, y, Width - x - PadX, _nameFont.LineHeight), Vellum, false, true);
            y += _nameFont.LineHeight + Gap;
        }

        var figureColour = _quiet ? Vellum * 0.7f : Glint;
        var figureWidth = (int)Math.Ceiling(_figureFont.MeasureString(_figure).Width);

        spriteBatch.DrawStringOnCtrl(this, _figure, _figureFont,
            new Rectangle(x, y, figureWidth + 2, _figureFont.LineHeight), figureColour, false, true);

        if (_climb.Length > 0) PaintClimb(spriteBatch, pixel, x, y, figureWidth);

        if (_skip is { } skip) PaintButton(spriteBatch, pixel, skip);

        y += _figureFont.LineHeight + Gap;

        if (_progress.Length > 0)
        {
            PaintSmall(spriteBatch, _progress, x, y, Glint * 0.8f);
            y += _smallFont.LineHeight;
        }

        foreach (var line in _hintLines)
        {
            PaintSmall(spriteBatch, line, x, y, Vellum);
            y += _smallFont.LineHeight;
        }
    }

    private void PaintSmall(SpriteBatch spriteBatch, string line, int x, int y, Color colour) =>
        spriteBatch.DrawStringOnCtrl(this, line, _smallFont,
            new Rectangle(x, y, Width - x - PadX, _smallFont.LineHeight), colour, false, true);

    /// <summary>SKIP: an outline that fills under the mouse, and a quiet one while the phone is
    /// being asked.</summary>
    private void PaintButton(SpriteBatch spriteBatch, Texture2D pixel, SkipState skip)
    {
        var asked = skip == SkipState.Asked;
        var line = asked ? Brass * 0.4f : Brass;

        if (!asked && MouseOver && _button.Contains(Pointer))
            spriteBatch.DrawOnCtrl(this, pixel, _button, Brass * 0.35f);

        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(_button.X, _button.Y, _button.Width, 1), line);
        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(_button.X, _button.Bottom - 1, _button.Width, 1), line);
        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(_button.X, _button.Y, 1, _button.Height), line);
        spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(_button.Right - 1, _button.Y, 1, _button.Height), line);

        spriteBatch.DrawStringOnCtrl(this, asked ? Words.SkipAsked : Words.Skip, _smallFont, _button,
            asked ? Vellum * 0.6f : Vellum, false, false, 1, HorizontalAlignment.Center, VerticalAlignment.Middle);
    }

    /// <summary>The arrow, then how far: level with the figure's middle.</summary>
    private void PaintClimb(SpriteBatch spriteBatch, Texture2D pixel, int x, int y, int figureWidth)
    {
        var arrowX = x + figureWidth + Gap * 4;
        var middle = y + _figureFont.LineHeight / 2;

        PaintArrow(spriteBatch, pixel, arrowX, middle, _climbWay > 0);

        spriteBatch.DrawStringOnCtrl(this, _climb, _climbFont,
            new Rectangle(arrowX + Arrow + Gap * 2, y, Width - arrowX, _figureFont.LineHeight), Vellum, false, true,
            1, HorizontalAlignment.Left, VerticalAlignment.Middle);
    }

    /// <summary>A small solid triangle, point up or down, centred on <paramref name="middle"/>: one
    /// row of pixels at a time, which is all a triangle this size is.</summary>
    private void PaintArrow(SpriteBatch spriteBatch, Texture2D pixel, int left, int middle, bool up)
    {
        var rows = (Arrow + 1) / 2;
        var top = middle - rows / 2;

        for (var row = 0; row < rows; row++)
        {
            var width = up ? 1 + row * 2 : Arrow - row * 2;
            var x = left + (Arrow - width) / 2;

            spriteBatch.DrawOnCtrl(this, pixel, new Rectangle(x, top + row, width, 1), Vellum);
        }
    }
}
