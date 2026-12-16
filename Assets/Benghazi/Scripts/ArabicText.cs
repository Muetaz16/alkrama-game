using System.Text;

// Arabic for a text drawer that knows nothing about Arabic. Unity's OnGUI labels put one glyph per character,
// left to right: Arabic written as it is typed comes out as separate letters in the wrong order. Shape() turns a
// string into what such a drawer needs: every letter replaced by the form it takes in its place in the word
// (alone, at the start, in the middle, at the end - the "presentation forms" U+FE80..U+FEFC, which Segoe UI,
// Tahoma and Arial all carry), lam + alef made into their one joined sign, and the whole line turned round so
// that drawing it left to right reads right to left. Latin words and numbers inside the line keep their order.
// Vowel marks are dropped. Enough for menu titles and names; it is not a full text engine.
public static class ArabicText
{
    // how many forms each letter has (1: stands alone; 2: alone / end - it does not join the next letter;
    // 4: alone / end / start / middle), for U+0621..U+063A and then U+0641..U+064A, in the order of the
    // presentation-forms block, which starts at U+FE80
    static readonly byte[] Forms =
    {
        1, 2, 2, 2, 2, 4, 2, 4, 2, 4, 4, 4, 4, 4, 2, 2, 2, 2, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 2, 2, 4
    };
    static readonly int[] First = MakeFirst();
    const char Tatweel = 'ـ', Lam = 'ل';

    static int[] MakeFirst()
    {
        var f = new int[Forms.Length]; int at = 0xFE80;
        for (int i = 0; i < Forms.Length; i++) { f[i] = at; at += Forms[i]; }
        return f;
    }

    static int Index(char c)
    {
        if (c >= 'ء' && c <= 'غ') return c - 0x0621;
        if (c >= 'ف' && c <= 'ي') return c - 0x0641 + 26;
        return -1;
    }

    static bool Mark(char c) { return c >= 'ً' && c <= 'ْ'; }

    // lam followed by one of the alefs is written as one sign
    static int Alef(char c) { return c == 'آ' ? 0 : c == 'أ' ? 1 : c == 'إ' ? 2 : c == 'ا' ? 3 : -1; }

    /// <summary>The string as a left-to-right drawer must be given it: letters joined, line turned round.</summary>
    public static string Shape(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) if (!Mark(c)) sb.Append(c);
        string s = sb.ToString(); int n = s.Length;
        var o = new char[n]; int m = 0;
        for (int i = 0; i < n; i++)
        {
            char c = s[i]; int idx = Index(c);
            if (idx < 0) { o[m++] = c; continue; }
            // the letter before joins on to this one if it has a "start" form; the one after can be joined if it has an "end" form
            bool prev = false, next = false;
            if (i > 0) { int p = Index(s[i - 1]); prev = s[i - 1] == Tatweel || (p >= 0 && Forms[p] == 4); }
            if (i + 1 < n) { int q = Index(s[i + 1]); next = s[i + 1] == Tatweel || (q >= 0 && Forms[q] >= 2); }
            if (c == Lam && i + 1 < n && Alef(s[i + 1]) >= 0)
            {
                o[m++] = (char)(0xFEF5 + Alef(s[i + 1]) * 2 + (prev ? 1 : 0));
                i++; continue;
            }
            int forms = Forms[idx];
            bool joinPrev = prev && forms >= 2, joinNext = next && forms == 4;
            o[m++] = (char)(First[idx] + (joinPrev ? (joinNext ? 3 : 1) : (joinNext ? 2 : 0)));
        }
        // right to left: turn the whole line round, mirror paired brackets, then put Latin words and numbers back in LTR order
        System.Array.Reverse(o, 0, m);
        for (int i = 0; i < m; i++)
        {
            o[i] = o[i] switch
            {
                '(' => ')', ')' => '(',
                '[' => ']', ']' => '[',
                '«' => '»', '»' => '«',
                '◄' => '►', '►' => '◄',
                '←' => '→', '→' => '←',
                _ => o[i]
            };
        }
        for (int i = 0; i < m; i++)
        {
            if (!Ltr(o[i])) continue;
            int j = i;
            while (j + 1 < m && (Ltr(o[j + 1]) || ((LtrBridge(o[j + 1]) || (o[j + 1] == ' ' && (Latin(o[j]) || (j + 2 < m && Latin(o[j + 2]))))) && j + 2 < m && Ltr(o[j + 2])))) j++;
            System.Array.Reverse(o, i, j - i + 1);
            i = j;
        }
        return new string(o, 0, m);
    }

    static bool Ltr(char c) { return c < '֐' && char.IsLetterOrDigit(c); }
    // (16 Dec 2026) a name of two Latin words ("MK MG5", "M249 SAW") is one run: its space does not turn the words round
    static bool Latin(char c) { return c < '\u0590' && char.IsLetter(c); }
    static bool LtrBridge(char c) { return c == ':' || c == '-' || c == '–' || c == '.' || c == '/'; }
}
