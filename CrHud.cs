using UnityEngine;

namespace Crusher;

internal sealed class CrHud
{
    private readonly CrView _view;
    private Font _font;
    private Texture2D _white;
    private GUIStyle _title;
    private GUIStyle _text;
    private GUIStyle _small;
    private float _scale = 1f;
    private float _shownHp = -1f;

    internal CrHud(CrView view)
    {
        _view = view;
    }

    internal void Draw()
    {
        Styles();
        CrSnapshot state = _view.State;
        switch (_view.Phase)
        {
            case CrPhase.Waiting:
                Banner("VS CRUSHER", "WAITING FOR PLAYERS " + state.Players.Count + "/" + Math.Max(1, state.MinPlayers));
                break;
            case CrPhase.Countdown:
                Banner("VS CRUSHER", "THE CRUSHER AWAKENS IN " + Mathf.CeilToInt(_view.Clock));
                break;
            case CrPhase.Playing:
                Playing(state);
                break;
            case CrPhase.Ended:
                HealthBar(state);
                Scores(state);
                switch ((CrWinner)state.Winner)
                {
                    case CrWinner.TeamA:
                    case CrWinner.TeamB:
                        byte team = state.Winner == (byte)CrWinner.TeamA ? CrTeam.A : CrTeam.B;
                        Banner(CrTeam.Name(team) + " WINS", state.Hp <= 0f ? "THEY SLEW THE CRUSHER" : "MOST DAMAGE TO THE CRUSHER", CrTeam.Color(team));
                        break;
                    case CrWinner.Players:
                        Banner("THE CRUSHER HAS FALLEN", "PLAYERS WIN", new Color(1f, 0.45f, 0.35f));
                        break;
                    default:
                        Banner("THE CRUSHER WINS", state.CrusherName.ToUpperInvariant() + (state.Competition ? " OUTSCORED EVERYONE" : " SURVIVED THE HUNT"), new Color(0.55f, 0.8f, 1f));
                        break;
                }

                break;
        }
    }

    private void Playing(CrSnapshot state)
    {
        HealthBar(state);
        float clock = _view.Clock;
        string time = Mathf.FloorToInt(clock / 60f) + ":" + Mathf.FloorToInt(clock % 60f).ToString("00");
        Label(new Rect(0f, S(86), Screen.width, S(30)), time + "   PLAYERS " + state.Alive + "/" + state.Total, _small,
            clock < 60f ? new Color(1f, 0.4f, 0.3f) : Color.white, TextAnchor.MiddleCenter);
        Scores(state);
        byte mine = _view.MyTeam;
        if (mine is CrTeam.A or CrTeam.B)
        {
            Label(new Rect(S(28), S(18), S(400), S(30)), "YOUR TEAM: " + CrTeam.Name(mine), _text, CrTeam.Color(mine), TextAnchor.MiddleLeft);
        }

        if (_view.IsCrusher)
        {
            Skills();
            return;
        }

        CrPlayerState me = _view.Me;
        if (me is { Crit: > 0 })
        {
            bool full = me.Crit >= 2;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * (full ? 10f : 4f));
            Color color = full ? new Color(1f, 0.25f, 0.18f) : new Color(1f, 0.85f, 0.45f);
            color.a = pulse;
            string text = full ? (me.CritLeft > 0f ? "CRITS " + Mathf.CeilToInt(me.CritLeft) : "CRITS") : "MINI-CRITS";
            Label(new Rect(0f, Screen.height - S(150), Screen.width, S(40)), text, _title, color, TextAnchor.MiddleCenter);
        }

        if (_view.Runner.Climbs > 0)
        {
            Label(new Rect(0f, Screen.height - S(110), Screen.width, S(26)), "CLIMB " + _view.Runner.Climbs, _small, new Color(0.8f, 0.9f, 1f), TextAnchor.MiddleCenter);
        }
    }

    private void HealthBar(CrSnapshot state)
    {
        if (state.MaxHp <= 0f)
        {
            return;
        }

        _shownHp = _shownHp < 0f ? state.Hp : Mathf.MoveTowards(_shownHp, state.Hp, Mathf.Max(30f, Mathf.Abs(_shownHp - state.Hp) * 4f) * Time.unscaledDeltaTime);
        float width = S(620);
        float x = (Screen.width - width) / 2f;
        var back = new Rect(x, S(46), width, S(32));
        Fill(new Rect(back.x - S(3), back.y - S(3), back.width + S(6), back.height + S(6)), new Color(0f, 0f, 0f, 0.75f));
        Fill(back, new Color(0.15f, 0.2f, 0.28f, 0.9f));
        float ratio = Mathf.Clamp01(state.Hp / state.MaxHp);
        float lag = Mathf.Clamp01(_shownHp / state.MaxHp);
        Fill(new Rect(back.x, back.y, back.width * Mathf.Max(ratio, lag), back.height), new Color(1f, 1f, 1f, 0.55f));
        Color fill = Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.35f, 0.75f, 1f), ratio);
        Fill(new Rect(back.x, back.y, back.width * ratio, back.height), fill);
        if (state.Dashing)
        {
            Fill(new Rect(back.x, back.y, back.width * ratio, S(6)), new Color(1f, 1f, 1f, 0.6f));
        }

        Label(back, Mathf.CeilToInt(state.Hp) + " / " + Mathf.CeilToInt(state.MaxHp), _small, Color.white, TextAnchor.MiddleCenter);
        string name = state.CrusherName.ToUpperInvariant() + "  -  " + CrProfiles.Title(state.Profile).ToUpperInvariant();
        Label(new Rect(0f, S(10), Screen.width, S(34)), name, _text, new Color(0.7f, 0.9f, 1f), TextAnchor.MiddleCenter);
    }

    private void Scores(CrSnapshot state)
    {
        if (!state.Competition)
        {
            return;
        }

        float y = S(116);
        float width = S(180);
        float x = (Screen.width - width * 3f) / 2f;
        (string Name, float Score, Color Color)[] rows =
        {
            (CrTeam.Name(CrTeam.A), state.ScoreA, CrTeam.Color(CrTeam.A)),
            (CrTeam.Name(CrTeam.B), state.ScoreB, CrTeam.Color(CrTeam.B)),
            (CrTeam.Name(CrTeam.Crusher), state.ScoreCrusher, CrTeam.Color(CrTeam.Crusher))
        };
        foreach (var row in rows)
        {
            Fill(new Rect(x + S(4), y, width - S(8), S(30)), new Color(0f, 0f, 0f, 0.45f));
            Label(new Rect(x, y, width, S(30)), row.Name + "  " + Mathf.FloorToInt(row.Score), _small, row.Color, TextAnchor.MiddleCenter);
            x += width;
        }
    }

    private void Skills()
    {
        var abilities = _view.Boss.Abilities;
        if (abilities == null)
        {
            return;
        }

        float y = Screen.height - S(40);
        foreach (CrSkill skill in abilities.Skills().Reverse())
        {
            bool ready = skill.Left <= 0f;
            Color color = skill.Active ? new Color(1f, 0.85f, 0.4f) : ready ? new Color(0.6f, 0.9f, 1f) : new Color(0.6f, 0.6f, 0.65f);
            string state = skill.Active ? "ACTIVE" : ready ? "READY" : Mathf.CeilToInt(skill.Left) + "s";
            if (skill.Name == "WRATH OF FROSTMOURNE" && ready)
            {
                color = new Color(1f, 0.25f, 0.2f, 0.75f + 0.25f * Mathf.Sin(Time.time * 8f));
                state = "CHARGED";
            }

            if (skill.Name == "CRUSHER JUMP")
            {
                int left = CrBoss.AirJumps - _view.Boss.AirJumpsUsed;
                state = skill.Active ? "USED" : left + "/" + CrBoss.AirJumps;
                color = skill.Active ? new Color(0.6f, 0.6f, 0.65f) : new Color(0.6f, 0.9f, 1f);
            }

            Fill(new Rect(S(18), y - S(3), S(470), S(32)), new Color(0f, 0f, 0f, 0.45f));
            Label(new Rect(S(28), y, S(300), S(26)), skill.Name, _small, color);
            Label(new Rect(S(28), y, S(450), S(26)), "[" + skill.Key + "]  " + state, _small, color, TextAnchor.MiddleRight);
            y -= S(38);
        }

        Label(new Rect(S(28), y, S(460), S(26)), "YOU ARE THE CRUSHER", _text, new Color(0.6f, 0.85f, 1f), TextAnchor.MiddleLeft);
    }

    private void Banner(string title, string line, Color? color = null)
    {
        Fill(new Rect(0f, Screen.height * 0.18f - S(10), Screen.width, S(110)), new Color(0f, 0f, 0f, 0.45f));
        Label(new Rect(0f, Screen.height * 0.18f, Screen.width, S(50)), title, _title, color ?? new Color(0.6f, 0.85f, 1f), TextAnchor.MiddleCenter);
        Label(new Rect(0f, Screen.height * 0.18f + S(54), Screen.width, S(34)), line, _text, Color.white, TextAnchor.MiddleCenter);
    }

    private void Fill(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, _white);
        GUI.color = Color.white;
    }

    private static void Label(Rect rect, string text, GUIStyle style, Color color, TextAnchor? anchor = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        TextAnchor previous = style.alignment;
        if (anchor != null)
        {
            style.alignment = anchor.Value;
        }

        GUI.color = new Color(0f, 0f, 0f, 0.85f * color.a);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        GUI.color = color;
        GUI.Label(rect, text, style);
        GUI.color = Color.white;
        style.alignment = previous;
    }

    private float S(float value) => value * _scale;

    private void Styles()
    {
        float scale = Screen.height / 1080f;
        if (_title != null && Mathf.Approximately(scale, _scale))
        {
            return;
        }

        _scale = scale;
        int Size(int value) => Mathf.Max(10, Mathf.RoundToInt(value * scale));
        _font ??= GameAccess.GameFont();
        if (!_white)
        {
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
        }

        _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(44), fontStyle = FontStyle.Bold };
        _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Size(26) };
        _small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Size(20) };
        foreach (GUIStyle style in new[] { _title, _text, _small })
        {
            style.font = _font;
            style.normal.textColor = Color.white;
            style.padding = new RectOffset(0, 0, 0, 0);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.wordWrap = false;
            style.clipping = TextClipping.Overflow;
        }
    }
}
