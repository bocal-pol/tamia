// Widget Bureau
// Un seul widget pour la musique (Spotify), l'agenda (Google) et les rappels « tibias ».
// Replié, il tient dans une petite pilule dans un coin de l'écran ; il se déplie au survol.
// Replié, il affiche en permanence le module par défaut (musique ou prochain événement de l'agenda). Déplié, la bulle
// montre un module à la fois, comme un carrousel : flèches, icônes, touches F1 à F6 ou molette passent de l'un à l'autre. Les rappels
// tibias apparaissent d'eux-mêmes à l'heure d'un exercice (et forment une page du carrousel s'ils sont activés).
//
// Compilation, dans PowerShell, depuis le dossier de ce fichier (csc.exe est fourni avec Windows) :
//   & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll /r:System.Web.Extensions.dll /out:WidgetBureau.exe WidgetBureau.cs
//
// Réglages : clic droit sur le widget ou sur son icône près de l'horloge.
// Données locales : %APPDATA%\WidgetBureau (réglages, journal des rappels tibias)
//                   %APPDATA%\WidgetAgenda (adresses d'agenda chiffrées, reprises de l'ancien widget)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

static class Programme
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--buddies") { Capture.Planche(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--capture") { Capture.Executer(args[1], args.Length > 2 ? args[2] : ""); return; }
        bool premiereInstance;
        using (Mutex mutex = new Mutex(true, @"Local\WidgetBureau", out premiereInstance))
        {
            if (!premiereInstance) return;
            Natif.SetProcessDPIAware();
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Appli());
        }
    }
}

// Mode de test : WidgetBureau.exe --capture <dossier> [fr|en|es] écrit des PNG du widget dans plusieurs états simulés,
// sans lancer le vrai widget ni écrire dans les réglages.
static class Capture
{
    // WidgetBureau.exe --buddies <dossier> : une planche par thème, un buddy par ligne, une expression par colonne.
    public static void Planche(string dossier)
    {
        Natif.SetProcessDPIAware();
        Directory.CreateDirectory(dossier);
        Expression[] exs = { Expression.Repos, Expression.Parle, Expression.Musique, Expression.Dort, Expression.Alerte };
        int n = Dessin.Cles.Length, cell = 130;
        foreach (bool clair in new bool[] { false, true })
            using (Bitmap image = new Bitmap(cell * exs.Length, cell * n))
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.Clear(clair ? ColorTranslator.FromHtml("#FBFBFB") : ColorTranslator.FromHtml("#1B1B1B"));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    for (int i = 0; i < n; i++)
                        for (int e = 0; e < exs.Length; e++)
                        {
                            Dessin.Espece = i;
                            Dessin.Buddy(g, new RectangleF(e * cell + 17, i * cell + 17, 96, 96), exs[e], 0.7, ColorTranslator.FromHtml("#0078D4"), exs[e] == Expression.Musique, 2.0);
                        }
                }
                image.Save(Path.Combine(dossier, "buddies-" + (clair ? "clair" : "sombre") + ".png"), ImageFormat.Png);
            }
        Environment.Exit(0);
    }

    public static void Executer(string dossier, string langue)
    {
        Lang.Choisir(langue == "en" ? 1 : langue == "es" ? 2 : 0); // WidgetBureau.exe --capture <dossier> [fr|en|es]
        Natif.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Directory.CreateDirectory(dossier);
        float echelle;
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) echelle = g.DpiX / 96f;
        foreach (bool clair in new bool[] { false, true })
        {
            Reglages r = Reglages.Charger();
            r.LectureSeule = true;
            r.Definir("Barre", false);
            r.Definir("Coin", "BasDroite");
            r.Definir("Tib.Muet", true);
            r.Definir("Buddy.Muet", false);
            EtatMusique m = new EtatMusique();
            m.Ouvert = true; m.EnLecture = true; m.Titre = "Bohemian Rhapsody"; m.Artiste = "Queen";
            m.Teinte = EtatMusique.TeintePour("Queen");
            EtatAgenda a = new EtatAgenda();
            AgendaSource s = new AgendaSource();
            s.Nom = "Perso"; s.Couleur = ColorTranslator.FromHtml("#3B82F6");
            DateTime n = DateTime.Now;
            s.Evenements.Add(new Evenement { Titre = "Point PO", Lieu = "Salle 2", Agenda = "Perso", Couleur = s.Couleur, Debut = n.AddMinutes(10), Fin = n.AddMinutes(40) });
            s.Evenements.Add(new Evenement { Titre = "Revue de code", Agenda = "Perso", Couleur = s.Couleur, Debut = n.AddHours(3), Fin = n.AddHours(4) });
            s.Evenements.Add(new Evenement { Titre = "Marché", Agenda = "Perso", Couleur = s.Couleur, Debut = n.Date.AddDays(((int)DayOfWeek.Saturday - (int)n.DayOfWeek + 7) % 7).AddHours(10), Fin = n.Date.AddDays(((int)DayOfWeek.Saturday - (int)n.DayOfWeek + 7) % 7).AddHours(11) });
            s.Evenements.Add(new Evenement { Titre = "Dentiste", Agenda = "Perso", Couleur = s.Couleur, Debut = n.Date.AddDays(1).AddHours(9), Fin = n.Date.AddDays(1).AddHours(10) });
            a.Agendas.Add(s); a.MiseAJour = n; a.JourCharge = n.Date;
            Tibias t = new Tibias(r);
            EtatMeteo me = new EtatMeteo();
            me.Ville = "Bruxelles"; me.Temp = 14.4; me.Vent = 18; me.Code = 61; me.Jour = true; me.MiseAJour = DateTime.Now;
            me.Previsions.Add(new Prevision { Jour = n.Date, Code = 61, Min = 9, Max = 15 });
            me.Previsions.Add(new Prevision { Jour = n.Date.AddDays(1), Code = 2, Min = 7, Max = 16 });
            me.Previsions.Add(new Prevision { Jour = n.Date.AddDays(2), Code = 71, Min = -1, Max = 3 });
            Minuteur mn = new Minuteur();
            Widget w = new Widget(echelle, r, m, a, t, me, mn);
            w.AppliquerTheme(clair ? Palette.Claire : Palette.Sombre, ColorTranslator.FromHtml("#0078D4"));
            string suf = clair ? "clair" : "sombre";
            Color fond = clair ? ColorTranslator.FromHtml("#DCE6F1") : ColorTranslator.FromHtml("#1B1B1B");

            w.Simuler(false); w.Capturer(Path.Combine(dossier, suf + "-1-repos-lecture.png"), fond);
            for (int i = 0; i < 8; i++) { w.TempsForce = 0.1 + i * 0.12; w.Capturer(Path.Combine(dossier, suf + "-12-headbang-" + i + ".png"), fond); }
            w.TempsForce = null;
            w.parole.Forcer("Tu écoutes Bohemian Rhapsody, de Queen.", 99999); w.Simuler(false);
            w.Capturer(Path.Combine(dossier, suf + "-2-annonce-morceau.png"), fond);
            w.parole.Forcer("Dans 10 min : Point PO (Salle 2).\nAujourd'hui : 2 événements. Premier : 14:00 Point PO.", 99999); w.Simuler(false);
            w.Capturer(Path.Combine(dossier, suf + "-3-annonce-agenda.png"), fond);
            w.parole.Taire(); w.Simuler(true); w.Capturer(Path.Combine(dossier, suf + "-4-survol.png"), fond);
            w.Page = Module.Agenda; w.Capturer(Path.Combine(dossier, suf + "-13-page-agenda.png"), fond);
            w.Page = Module.Tibias; w.Capturer(Path.Combine(dossier, suf + "-14-page-tibias.png"), fond);
            r.Definir("Module.Defaut", "agenda"); w.Simuler(false); w.Capturer(Path.Combine(dossier, suf + "-15-defaut-agenda-repos.png"), fond);
            w.Simuler(true); w.Page = Module.Musique; w.Capturer(Path.Combine(dossier, suf + "-16-defaut-agenda-page-musique.png"), fond);
            r.Definir("Module.Defaut", "musique"); w.Simuler(false);
            m.EnLecture = false; w.Simuler(false); w.Capturer(Path.Combine(dossier, suf + "-5-pause.png"), fond);
            m.Ouvert = false; m.Titre = m.Artiste = ""; w.Simuler(false); w.Capturer(Path.Combine(dossier, suf + "-6-spotify-absent.png"), fond);
            m.Ouvert = true; m.EnLecture = true;
            m.Titre = "Bohemian Rhapsody (Remastered 2011) — Live at Wembley Stadium"; m.Artiste = "Queen, David Bowie";
            w.Simuler(false); w.Capturer(Path.Combine(dossier, suf + "-11-titre-long.png"), fond);
            m.Ouvert = true; m.EnLecture = true; m.Titre = "Bohemian Rhapsody"; m.Artiste = "Queen";
            t.Declencher(); w.ModuleTemporaire = Module.Tibias; w.Simuler(true);
            w.Capturer(Path.Combine(dossier, suf + "-7-alerte-tibias.png"), fond);

            // Dans la barre des tâches : bande compacte, bulles vers le haut.
            Reglages rb = Reglages.Charger();
            rb.LectureSeule = true;
            rb.Definir("Barre", true); rb.Definir("Coin", "Libre"); rb.Definir("X", 120); rb.Definir("Tib.Muet", true);
            Widget wb = new Widget(echelle, rb, m, a, new Tibias(rb), me, mn);
            wb.AppliquerTheme(clair ? Palette.Claire : Palette.Sombre, ColorTranslator.FromHtml("#0078D4"));
            wb.Simuler(false); wb.Capturer(Path.Combine(dossier, suf + "-8-barre-repos.png"), fond);
            wb.parole.Forcer("Tu écoutes Bohemian Rhapsody, de Queen.", 99999); wb.Simuler(false);
            wb.Capturer(Path.Combine(dossier, suf + "-9-barre-annonce.png"), fond);
            wb.parole.Taire(); wb.Simuler(true); wb.Capturer(Path.Combine(dossier, suf + "-10-barre-survol.png"), fond);
        }
        Environment.Exit(0);
    }
}

static class Natif
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modificateurs, uint touche);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [StructLayout(LayoutKind.Sequential)] public struct PointN { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct TailleN { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Melange { public byte Op, Drapeaux, Alpha, Format; }
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr objet);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr objet);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr dcDest, ref PointN pDest, ref TailleN taille, IntPtr dcSrc, ref PointN pSrc, int cle, ref Melange melange, int drapeaux);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    // Réglage Windows « Effets d'animation » (Accessibilité) : s'il est coupé, le widget reste immobile.
    public static bool AnimationsWindows()
    {
        bool actif = true;
        try { if (!SystemParametersInfo(0x1042, 0, ref actif, 0)) actif = true; } // SPI_GETCLIENTAREAANIMATION
        catch { actif = true; }
        return actif;
    }
}

static class Dossiers
{
    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string Bureau = Path.Combine(AppData, "WidgetBureau");
}

// Réglages simples « clé=valeur », dans %APPDATA%\WidgetBureau\reglages.txt
class Reglages
{
    readonly Dictionary<string, string> valeurs = new Dictionary<string, string>();
    readonly string fichier = Path.Combine(Dossiers.Bureau, "reglages.txt");
    public bool LectureSeule; // mode --capture : rien n'est écrit sur le disque

    public static Reglages Charger()
    {
        Reglages r = new Reglages();
        try
        {
            if (File.Exists(r.fichier))
                foreach (string ligne in File.ReadAllLines(r.fichier))
                {
                    int i = ligne.IndexOf('=');
                    if (i > 0) r.valeurs[ligne.Substring(0, i).Trim()] = ligne.Substring(i + 1).Trim();
                }
        }
        catch { }
        return r;
    }

    public string Texte(string cle, string defaut)
    {
        string v;
        return valeurs.TryGetValue(cle, out v) ? v : defaut;
    }

    public int Entier(string cle, int defaut)
    {
        int n;
        return int.TryParse(Texte(cle, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : defaut;
    }

    public bool Oui(string cle, bool defaut)
    {
        string v = Texte(cle, "");
        return v.Length == 0 ? defaut : v != "0";
    }

    public void Definir(string cle, object valeur)
    {
        valeurs[cle] = valeur is bool ? ((bool)valeur ? "1" : "0") : Convert.ToString(valeur, CultureInfo.InvariantCulture);
        if (LectureSeule) return;
        try
        {
            Directory.CreateDirectory(Dossiers.Bureau);
            List<string> lignes = new List<string>();
            foreach (KeyValuePair<string, string> kv in valeurs) lignes.Add(kv.Key + "=" + kv.Value);
            File.WriteAllLines(fichier, lignes.ToArray());
        }
        catch { }
    }
}

// ---------- Langue : français, anglais, espagnol (choix par clic droit, réglage « Langue ») ----------
static class Lang
{
    public static int Code; // 0 français, 1 anglais, 2 espagnol
    public static CultureInfo Culture = new CultureInfo("fr-BE");

    public static void Choisir(int code)
    {
        Code = code < 0 || code > 2 ? 0 : code;
        Culture = new CultureInfo(Code == 1 ? "en-GB" : Code == 2 ? "es-ES" : "fr-BE");
    }

    public static string T(string fr, string en, string es) { return Code == 1 ? en : Code == 2 ? es : fr; }
}

// ---------- Apparence ----------
static class Theme
{
    static object Lire(string cle, string nom)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(cle))
                return k == null ? null : k.GetValue(nom);
        }
        catch { return null; }
    }

    // Suit le thème de la barre des tâches (Paramètres > Personnalisation > Couleurs).
    public static bool Clair()
    {
        object v = Lire(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme");
        return v is int && (int)v == 1;
    }

    // Couleur d'accentuation de Windows (format 0xAABBGGRR)
    public static Color Accent()
    {
        object v = Lire(@"Software\Microsoft\Windows\DWM", "AccentColor");
        if (!(v is int)) return ColorTranslator.FromHtml("#0078D4");
        int a = (int)v;
        return Color.FromArgb(a & 0xFF, (a >> 8) & 0xFF, (a >> 16) & 0xFF);
    }
}

class Palette
{
    public Color Fond, Survol, Surligne, Bordure, Texte, Discret, Erreur, Eteint, Ambre;

    // Couleurs fixes : tuile des tibias, alerte, et les trois feux de la règle des feux.
    public static readonly Color Sarcelle = ColorTranslator.FromHtml("#0F766E");
    public static readonly Color TuileAmbre = ColorTranslator.FromHtml("#B45309");
    public static readonly Color FeuVert = ColorTranslator.FromHtml("#22A355");
    public static readonly Color FeuOrange = ColorTranslator.FromHtml("#E39B0B");
    public static readonly Color FeuRouge = ColorTranslator.FromHtml("#E5484D");

    public static readonly Palette Sombre = new Palette
    {
        Fond = ColorTranslator.FromHtml("#2C2C2C"),
        Survol = ColorTranslator.FromHtml("#333333"),
        Surligne = ColorTranslator.FromHtml("#3D3D3D"),
        Bordure = ColorTranslator.FromHtml("#474747"),
        Texte = ColorTranslator.FromHtml("#FFFFFF"),
        Discret = ColorTranslator.FromHtml("#ABABAB"),
        Erreur = ColorTranslator.FromHtml("#FF7A7A"),
        Eteint = ColorTranslator.FromHtml("#4A4A4A"),
        Ambre = ColorTranslator.FromHtml("#F0B54A")
    };
    public static readonly Palette Claire = new Palette
    {
        Fond = ColorTranslator.FromHtml("#FBFBFB"),
        Survol = ColorTranslator.FromHtml("#F3F3F3"),
        Surligne = ColorTranslator.FromHtml("#EAEAEA"),
        Bordure = ColorTranslator.FromHtml("#DADADA"),
        Texte = ColorTranslator.FromHtml("#1B1B1B"),
        Discret = ColorTranslator.FromHtml("#5F5F5F"),
        Erreur = ColorTranslator.FromHtml("#B91C1C"),
        Eteint = ColorTranslator.FromHtml("#A3A3A3"),
        Ambre = ColorTranslator.FromHtml("#A04A06")
    };
}

static class Dessin
{
    public static Color Melanger(Color a, Color b, float t)
    {
        return Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color Desaturer(Color c, float force)
    {
        int gris = (int)(0.3 * c.R + 0.59 * c.G + 0.11 * c.B);
        return Melanger(c, Color.FromArgb(gris, gris, gris), force);
    }

    public static int Ecart(Color a, Color b)
    {
        return Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
    }

    public static Color Encre(Color fond)
    {
        double clarte = (0.299 * fond.R + 0.587 * fond.G + 0.114 * fond.B) / 255;
        return clarte > 0.62 ? Color.FromArgb(27, 27, 27) : Color.White;
    }

    public static GraphicsPath Arrondi(RectangleF r, float rayon)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(rayon * 2, Math.Min(r.Width, r.Height));
        if (d < 1.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Remplir(Graphics g, RectangleF r, float rayon, Color c)
    {
        using (GraphicsPath p = Arrondi(r, rayon))
        using (SolidBrush b = new SolidBrush(c))
            g.FillPath(b, p);
    }

    // Égaliseur : barres arrondies posées sur une même ligne de base.
    public static void Barres(Graphics g, RectangleF zone, float[] hauteurs, Color c)
    {
        int n = hauteurs.Length;
        float largeur = zone.Width / (n + (n - 1) * 0.75f), ecart = largeur * 0.75f;
        for (int i = 0; i < n; i++)
        {
            float h = Math.Max(largeur, zone.Height * hauteurs[i]);
            Remplir(g, new RectangleF(zone.X + i * (largeur + ecart), zone.Bottom - h, largeur, h), largeur / 2, c);
        }
    }

    // Empreinte de pied : la plante, puis les orteils du plus gros au plus petit.
    public static void Pied(Graphics g, RectangleF r, Color c)
    {
        float w = r.Width, h = r.Height;
        using (SolidBrush b = new SolidBrush(c))
        {
            g.FillEllipse(b, r.X + w * 0.30f, r.Y + h * 0.38f, w * 0.40f, h * 0.50f);
            float[,] orteils = { { 0.27f, 0.17f, 0.17f }, { 0.45f, 0.12f, 0.12f }, { 0.58f, 0.15f, 0.105f }, { 0.68f, 0.22f, 0.09f } };
            for (int i = 0; i < 4; i++)
                g.FillEllipse(b, r.X + w * orteils[i, 0], r.Y + h * orteils[i, 1], w * orteils[i, 2], w * orteils[i, 2]);
        }
    }

    // Tête de tamia, dessinée dans un disque de la couleur « fond ». t = temps en secondes (animation).
    static readonly Color PelageTamia = ColorTranslator.FromHtml("#C2762F");
    static readonly Color RayureTamia = ColorTranslator.FromHtml("#4A2A12");
    static readonly Color CremeTamia = ColorTranslator.FromHtml("#F6E7CB");
    static readonly Font PoliceZ = new Font("Segoe UI Semibold", 8f);

    static void Ellipse(Graphics g, RectangleF r, float x, float y, float w, float h, Color c)
    {
        using (SolidBrush b = new SolidBrush(c))
            g.FillEllipse(b, r.X + r.Width * x, r.Y + r.Height * y, r.Width * w, r.Height * h);
    }

    public static void Tamia(Graphics g, RectangleF r, Expression ex, double t, Color fond, bool animer, bool carre = false)
    {
        GraphicsState etat = g.Save();
        using (SolidBrush b = new SolidBrush(fond))
        {
            if (carre) using (GraphicsPath tuile = Arrondi(r, r.Width * 0.22f)) g.FillPath(b, tuile);
            else g.FillEllipse(b, r);
        }
        using (GraphicsPath disque = new GraphicsPath())
        {
            if (carre) disque.AddPath(Arrondi(r, r.Width * 0.22f), false); else disque.AddEllipse(r);
            g.SetClip(disque, CombineMode.Intersect);
        }
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height * 0.55f;
        if (animer)
        {
            if (ex == Expression.Musique)
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform((float)Math.Sin(t * 3.2) * 6f);
                g.TranslateTransform(-cx, -cy + (float)Math.Abs(Math.Sin(t * 3.2)) * -r.Height * 0.03f);
            }
            else if (ex == Expression.Alerte) g.TranslateTransform((float)Math.Sin(t * 22) * r.Width * 0.015f, 0);
            else if (ex == Expression.Dort) g.TranslateTransform(0, (float)Math.Sin(t * 1.3) * r.Height * 0.015f);
        }
        float oreille = ex == Expression.Alerte ? -0.05f : 0f;
        Ellipse(g, r, 0.14f, 0.06f + oreille, 0.24f, 0.26f, PelageTamia);
        Ellipse(g, r, 0.62f, 0.06f + oreille, 0.24f, 0.26f, PelageTamia);
        Ellipse(g, r, 0.20f, 0.12f + oreille, 0.12f, 0.15f, ColorTranslator.FromHtml("#E9A48C"));
        Ellipse(g, r, 0.68f, 0.12f + oreille, 0.12f, 0.15f, ColorTranslator.FromHtml("#E9A48C"));
        Ellipse(g, r, 0.08f, 0.18f, 0.84f, 0.74f, PelageTamia);                 // tête
        Ellipse(g, r, 0.32f, 0.19f, 0.06f, 0.30f, RayureTamia);                // rayures du front
        Ellipse(g, r, 0.62f, 0.19f, 0.06f, 0.30f, RayureTamia);
        Ellipse(g, r, 0.47f, 0.19f, 0.06f, 0.22f, CremeTamia);
        Ellipse(g, r, 0.13f, 0.52f, 0.37f, 0.34f, CremeTamia);                 // joues
        Ellipse(g, r, 0.50f, 0.52f, 0.37f, 0.34f, CremeTamia);

        float yeux = 0.41f;
        bool ferme = ex == Expression.Dort || (animer && (t % 4.0) > 3.85);     // clignement
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 0.25f : 0.63f;
            if (ferme)
                using (Pen p = new Pen(RayureTamia, Math.Max(1.5f, r.Width * 0.035f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawArc(p, r.X + r.Width * x, r.Y + r.Height * (yeux - 0.02f), r.Width * 0.12f, r.Height * 0.08f, ex == Expression.Musique ? 180 : 0, 180);
                }
            else
            {
                float d = ex == Expression.Alerte ? 0.15f : 0.12f;
                Ellipse(g, r, x - (d - 0.12f) / 2, yeux - (d - 0.12f) / 2 - 0.02f, d, d, Color.FromArgb(28, 18, 12));
                Ellipse(g, r, x + 0.01f, yeux - 0.015f, 0.04f, 0.04f, Color.White);
            }
        }
        Ellipse(g, r, 0.43f, 0.56f, 0.14f, 0.09f, Color.FromArgb(58, 35, 20));  // museau
        float dent = ex == Expression.Parle && animer ? (float)Math.Abs(Math.Sin(t * 12)) * 0.04f : 0f;
        using (GraphicsPath p1 = Arrondi(new RectangleF(r.X + r.Width * 0.44f, r.Y + r.Height * (0.65f + dent), r.Width * 0.055f, r.Height * 0.11f), r.Width * 0.02f))
        using (GraphicsPath p2 = Arrondi(new RectangleF(r.X + r.Width * 0.505f, r.Y + r.Height * (0.65f + dent), r.Width * 0.055f, r.Height * 0.11f), r.Width * 0.02f))
        using (SolidBrush blanc = new SolidBrush(Color.White))
        using (Pen bord = new Pen(Color.FromArgb(150, 110, 80), 1f))
        {
            g.FillPath(blanc, p1); g.FillPath(blanc, p2);
            g.DrawPath(bord, p1); g.DrawPath(bord, p2);
        }
        g.Restore(etat);
        if (ex == Expression.Dort)
        {
            float o = animer ? (float)((t * 0.5) % 1.0) : 0.3f;
            using (SolidBrush z = new SolidBrush(Color.FromArgb((int)(230 * (1 - o)), Encre(fond))))
                g.DrawString("z", PoliceZ, z, r.X + r.Width * (0.68f + 0.1f * o), r.Y + r.Height * (0.0f - 0.1f * o));
        }
    }

    // Le buddy : un visage de tamia presque carré, oreilles comprises, sans fond. Sa silhouette sert de forme à la fenêtre.
    // Le buddy choisi : 0 tamia, 1 patate, 2 mésange charbonnière, puis les personnages (voir Cles). Réglage « Buddy.Espece ».
    public static int Espece;

    // ---------- Buddy personnalisé : une image PNG importée par l'utilisateur ----------
    public const int IndexPerso = 9;        // numéro de « Espece » du buddy importé (les neuf autres suivent Cles)
    public static Bitmap ImagePerso;   // null tant qu'aucune image n'est importée
    const int CotePerso = 256, TaillePersoMax = 8 * 1024 * 1024;
    public static readonly string FichierPerso = Path.Combine(Dossiers.Bureau, Path.Combine("buddies", "perso.png"));

    // Charge l'image déjà importée. Renvoie false s'il n'y en a pas ou si elle est illisible.
    public static bool ChargerPerso()
    {
        try
        {
            if (!File.Exists(FichierPerso)) return false;
            byte[] octets = File.ReadAllBytes(FichierPerso);   // lue en mémoire : le fichier ne reste pas verrouillé
            using (MemoryStream flux = new MemoryStream(octets))
            using (Image brute = Image.FromStream(flux))
            {
                Bitmap copie = new Bitmap(brute.Width, brute.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(copie)) g.DrawImage(brute, 0, 0, brute.Width, brute.Height);
                if (ImagePerso != null) ImagePerso.Dispose();
                ImagePerso = copie;
            }
            return true;
        }
        catch { return false; }
    }

    // Copie l'image choisie dans les réglages, réduite à 256 px au plus. Renvoie null si tout va bien, sinon le message à montrer.
    public static string ImporterPerso(string source)
    {
        try
        {
            if (!string.Equals(Path.GetExtension(source), ".png", StringComparison.OrdinalIgnoreCase))
                return Lang.T("Ce fichier n'est pas un PNG. Choisis une image .png, de préférence avec un fond transparent.", "This file is not a PNG. Choose a .png image, preferably with a transparent background.", "Este archivo no es un PNG. Elige una imagen .png, a ser posible con fondo transparente.");
            if (new FileInfo(source).Length > TaillePersoMax)
                return Lang.T("Cette image est trop lourde (plus de 8 Mo). Réduis-la, puis réessaie.", "This image is too big (over 8 MB). Make it smaller, then try again.", "Esta imagen es demasiado pesada (más de 8 MB). Redúcela y vuelve a intentarlo.");
            byte[] octets = File.ReadAllBytes(source);
            using (MemoryStream flux = new MemoryStream(octets))
            using (Image brute = Image.FromStream(flux))
            {
                if (brute.Width < 16 || brute.Height < 16 || brute.Width > 8000 || brute.Height > 8000)
                    return Lang.T("Les dimensions de l'image ne conviennent pas (entre 16 et 8000 pixels de côté). Choisis une autre image.", "The size of the image is not suitable (16 to 8000 pixels per side). Choose another image.", "El tamaño de la imagen no es adecuado (de 16 a 8000 píxeles por lado). Elige otra imagen.");
                float echelle = Math.Min(1f, (float)CotePerso / Math.Max(brute.Width, brute.Height));
                int w = Math.Max(1, (int)Math.Round(brute.Width * echelle)), h = Math.Max(1, (int)Math.Round(brute.Height * echelle));
                // On enregistre notre propre version : métadonnées et contenu étranger du fichier d'origine ne sont pas conservés.
                using (Bitmap reduite = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(reduite))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(brute, 0, 0, w, h);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(FichierPerso));
                    string temporaire = FichierPerso + ".tmp";
                    reduite.Save(temporaire, ImageFormat.Png);
                    if (File.Exists(FichierPerso)) File.Delete(FichierPerso);
                    File.Move(temporaire, FichierPerso);
                }
            }
            if (!ChargerPerso())
                return Lang.T("L'image a été copiée mais ne se relit pas. Réessaie avec un autre fichier PNG.", "The image was copied but cannot be read back. Try another PNG file.", "La imagen se copió pero no se puede releer. Prueba con otro archivo PNG.");
            return null;
        }
        catch (OutOfMemoryException)
        {
            return Lang.T("Ce fichier n'est pas une image valide. Choisis un vrai fichier PNG.", "This file is not a valid image. Choose a real PNG file.", "Este archivo no es una imagen válida. Elige un archivo PNG real.");
        }
        catch (Exception)
        {
            return Lang.T("Impossible de copier l'image dans les réglages. Vérifie qu'elle n'est pas ouverte ailleurs et que le disque n'est pas plein.", "Cannot copy the image into the settings. Check that it is not open elsewhere and that the disk is not full.", "No se puede copiar la imagen en los ajustes. Comprueba que no está abierta en otro sitio y que el disco no está lleno.");
        }
    }

    public static void SupprimerPerso()
    {
        if (ImagePerso != null) { ImagePerso.Dispose(); ImagePerso = null; }
        try { if (File.Exists(FichierPerso)) File.Delete(FichierPerso); } catch { }
    }

    // L'image tient dans le carré du buddy sans être déformée, posée en bas et centrée.
    static RectangleF AjusterPerso(RectangleF r)
    {
        float e = Math.Min(r.Width / ImagePerso.Width, r.Height / ImagePerso.Height);
        float w = ImagePerso.Width * e, h = ImagePerso.Height * e;
        return new RectangleF(r.X + (r.Width - w) / 2, r.Bottom - h, w, h);
    }

    static GraphicsPath SilhouettePerso(RectangleF r)
    {
        RectangleF a = AjusterPerso(r);
        GraphicsPath p = new GraphicsPath();
        p.AddPath(Arrondi(a, Math.Min(a.Width, a.Height) * 0.18f), false);
        return p;
    }

    // Un liseré de la couleur du contour (artiste en cours, ambre en alerte) autour de l'image, comme pour les autres buddies.
    static void BuddyPerso(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz)
    {
        GraphicsState etat = g.Save();
        using (Matrix mv = Mouvement(r, ex, t, animer, hz)) g.MultiplyTransform(mv);
        RectangleF a = AjusterPerso(r);
        using (GraphicsPath sil = SilhouettePerso(r))
        using (SolidBrush b = new SolidBrush(contour)) g.FillPath(b, sil);
        float marge = Math.Min(a.Width, a.Height) * 0.05f;
        RectangleF dedans = new RectangleF(a.X + marge, a.Y + marge, a.Width - 2 * marge, a.Height - 2 * marge);
        InterpolationMode ancien = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(ImagePerso, dedans);
        g.InterpolationMode = ancien;
        g.Restore(etat);
    }

    public static GraphicsPath Silhouette(RectangleF r)
    {
        if (Espece == IndexPerso && ImagePerso != null) return SilhouettePerso(r);
        if (Espece >= 3 && Espece != IndexPerso) return Persos[Espece - 3].Forme(r);
        return Espece == 1 ? FormePatate(r) : Espece == 2 ? FormeMesange(r) : SilhouetteTamia(r); // inclut Perso sans image
    }

    static GraphicsPath SilhouetteTamia(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Arrondi(new RectangleF(r.X + r.Width * 0.05f, r.Y + r.Height * 0.15f, r.Width * 0.90f, r.Height * 0.82f), r.Width * 0.26f), false);
        p.AddEllipse(r.X + r.Width * 0.05f, r.Y + r.Height * 0.03f, r.Width * 0.28f, r.Height * 0.28f);
        p.AddEllipse(r.X + r.Width * 0.67f, r.Y + r.Height * 0.03f, r.Width * 0.28f, r.Height * 0.28f);
        return p;
    }

    // Mouvement du buddy (dodelinement en musique, tremblement en alerte, respiration au repos) ; le même pour la forme.
    public static Matrix Mouvement(RectangleF r, Expression ex, double t, bool animer, double hz = 2.0)
    {
        Matrix m = new Matrix();
        if (!animer) return m;
        PointF pivot = new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.95f);
        if (ex == Expression.Musique)
        {
            // Headbang : la tête bascule d'un côté puis de l'autre (une fois toutes les deux pulsations) et plonge sur chaque temps fort.
            double phase = 2 * Math.PI * hz * t;
            float coup = (float)Math.Pow((1 - Math.Cos(phase)) / 2, 2);
            m.RotateAt((float)Math.Sin(phase / 2) * 14f, pivot);
            m.Translate(0, coup * r.Height * 0.06f, MatrixOrder.Append);
        }
        else if (ex == Expression.Alerte) m.Translate((float)Math.Sin(t * 22) * r.Width * 0.012f, 0, MatrixOrder.Append);
        else if (ex == Expression.Dort) m.Translate(0, (float)Math.Sin(t * 1.3) * r.Height * 0.012f, MatrixOrder.Append);
        return m;
    }

    public static void Buddy(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz = 2.0)
    {
        if (Espece == IndexPerso && ImagePerso != null) BuddyPerso(g, r, ex, t, contour, animer, hz);
        else if (Espece == IndexPerso) BuddyTamia(g, r, ex, t, contour, animer, hz);
        else if (Espece == 1) BuddyPatate(g, r, ex, t, contour, animer, hz);
        else if (Espece == 2) BuddyMesange(g, r, ex, t, contour, animer, hz);
        else if (Espece >= 3) BuddyGenerique(g, r, ex, t, contour, animer, hz, Persos[Espece - 3]);
        else BuddyTamia(g, r, ex, t, contour, animer, hz);
    }

    static void BuddyTamia(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz)
    {
        GraphicsState etat = g.Save();
        using (Matrix mv = Mouvement(r, ex, t, animer, hz)) g.MultiplyTransform(mv);
        using (GraphicsPath sil = SilhouetteTamia(r))
        using (SolidBrush b = new SolidBrush(contour)) g.FillPath(b, sil);
        // Pelage un peu plus petit : il laisse un liseré de la couleur du contour (artiste en cours, ambre en alerte).
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height * 0.58f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(0.92f, 0.92f);
        g.TranslateTransform(-cx, -cy);
        Color rose = ColorTranslator.FromHtml("#E9A48C");
        Ellipse(g, r, 0.05f, 0.03f, 0.28f, 0.28f, PelageTamia);
        Ellipse(g, r, 0.67f, 0.03f, 0.28f, 0.28f, PelageTamia);
        Ellipse(g, r, 0.11f, 0.09f, 0.16f, 0.16f, rose);
        Ellipse(g, r, 0.73f, 0.09f, 0.16f, 0.16f, rose);
        using (GraphicsPath visage = Arrondi(new RectangleF(r.X + r.Width * 0.05f, r.Y + r.Height * 0.15f, r.Width * 0.90f, r.Height * 0.82f), r.Width * 0.26f))
        using (SolidBrush b = new SolidBrush(PelageTamia)) g.FillPath(b, visage);
        Ellipse(g, r, 0.30f, 0.15f, 0.07f, 0.30f, RayureTamia);   // rayures du front
        Ellipse(g, r, 0.63f, 0.15f, 0.07f, 0.30f, RayureTamia);
        Ellipse(g, r, 0.465f, 0.15f, 0.07f, 0.22f, CremeTamia);
        Ellipse(g, r, 0.10f, 0.52f, 0.42f, 0.40f, CremeTamia);    // joues
        Ellipse(g, r, 0.48f, 0.52f, 0.42f, 0.40f, CremeTamia);
        Ellipse(g, r, 0.15f, 0.60f, 0.11f, 0.07f, Color.FromArgb(120, rose));
        Ellipse(g, r, 0.74f, 0.60f, 0.11f, 0.07f, Color.FromArgb(120, rose));

        bool ferme = ex == Expression.Dort || (animer && (t % 4.0) > 3.85);
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 0.30f : 0.70f, d = ex == Expression.Alerte ? 0.17f : 0.13f;
            if (ex == Expression.Musique && !ferme)
            {
                // yeux serrés en chevrons « > < » pendant le headbang
                using (Pen p = new Pen(RayureTamia, Math.Max(1.5f, r.Width * 0.045f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    float sens = i == 0 ? 1f : -1f, ex0 = x - sens * 0.05f, ex1 = x + sens * 0.04f;
                    g.DrawLines(p, new PointF[] { new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.40f), new PointF(r.X + r.Width * ex1, r.Y + r.Height * 0.45f), new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.50f) });
                }
            }
            else if (ferme)
                using (Pen p = new Pen(RayureTamia, Math.Max(1.5f, r.Width * 0.04f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    // yeux fermés : arc vers le bas ; contents en musique : arc vers le haut
                    g.DrawArc(p, r.X + r.Width * (x - 0.065f), r.Y + r.Height * (ferme && ex == Expression.Dort ? 0.43f : 0.44f), r.Width * 0.13f, r.Height * 0.09f, ferme && ex == Expression.Dort ? 0 : 180, 180);
                }
            else
            {
                Ellipse(g, r, x - d / 2, 0.45f - d / 2, d, d, Color.FromArgb(28, 18, 12));
                Ellipse(g, r, x - d / 2 + 0.03f, 0.45f - d / 2 + 0.015f, 0.05f, 0.05f, Color.White);
            }
        }
        Ellipse(g, r, 0.43f, 0.585f, 0.14f, 0.09f, Color.FromArgb(58, 35, 20));  // museau
        float dent = ex == Expression.Parle && animer ? (float)Math.Abs(Math.Sin(t * 12)) * 0.04f
            : ex == Expression.Musique && animer ? (float)Math.Pow((1 - Math.Cos(2 * Math.PI * hz * t)) / 2, 2) * 0.05f : 0f;
        using (GraphicsPath p1 = Arrondi(new RectangleF(r.X + r.Width * 0.45f, r.Y + r.Height * (0.69f + dent), r.Width * 0.05f, r.Height * 0.12f), r.Width * 0.02f))
        using (GraphicsPath p2 = Arrondi(new RectangleF(r.X + r.Width * 0.50f, r.Y + r.Height * (0.69f + dent), r.Width * 0.05f, r.Height * 0.12f), r.Width * 0.02f))
        using (SolidBrush blanc = new SolidBrush(Color.White))
        using (Pen bord = new Pen(Color.FromArgb(150, 110, 80), 1f))
        {
            g.FillPath(blanc, p1); g.FillPath(blanc, p2);
            g.DrawPath(bord, p1); g.DrawPath(bord, p2);
        }
        if (ex == Expression.Dort)
        {
            float o = animer ? (float)((t * 0.5) % 1.0) : 0.3f;
            using (SolidBrush z = new SolidBrush(Color.FromArgb((int)(240 * (1 - o)), CremeTamia)))
                g.DrawString("z", PoliceZ, z, r.X + r.Width * (0.70f + 0.05f * o), r.Y + r.Height * (0.18f - 0.05f * o));
        }
        g.Restore(etat);
    }

    // Petite feuille de calendrier, en contour.
    public static void Calendrier(Graphics g, RectangleF r, Color c, float trait)
    {
        using (Pen p = new Pen(c, trait))
        {
            RectangleF corps = new RectangleF(r.X + trait / 2, r.Y + r.Height * 0.16f, r.Width - trait, r.Height * 0.82f);
            using (GraphicsPath chemin = Arrondi(corps, r.Width * 0.16f)) g.DrawPath(p, chemin);
            g.DrawLine(p, corps.X, corps.Y + corps.Height * 0.32f, corps.Right, corps.Y + corps.Height * 0.32f);
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLine(p, r.X + r.Width * 0.3f, r.Y, r.X + r.Width * 0.3f, r.Y + r.Height * 0.28f);
            g.DrawLine(p, r.X + r.Width * 0.7f, r.Y, r.X + r.Width * 0.7f, r.Y + r.Height * 0.28f);
        }
    }

    // ---------- Patate et mésange charbonnière : buddies au choix (menu « Buddy ») ----------
    static readonly Color PeauPatate = ColorTranslator.FromHtml("#C9A063");
    static readonly Color OmbrePatate = ColorTranslator.FromHtml("#A8803F");
    static readonly Color TachePatate = ColorTranslator.FromHtml("#8E6A38");
    static readonly Color EclatPatate = ColorTranslator.FromHtml("#EBD2A0");
    static readonly Color EncrePatate = ColorTranslator.FromHtml("#3A2412");
    static readonly Color JouePatate = ColorTranslator.FromHtml("#E9917E");
    // Forme de patate : un ovale allongé et penché, bosselé, avec un creux sur le dessus. Elle sert aussi de forme à la fenêtre.
    static GraphicsPath FormePatate(RectangleF r)
    {
        float[,] pts = {
            { 0.03f, 0.52f }, { 0.10f, 0.29f }, { 0.30f, 0.17f }, { 0.51f, 0.21f }, { 0.71f, 0.11f },
            { 0.90f, 0.24f }, { 0.98f, 0.52f }, { 0.91f, 0.80f }, { 0.68f, 0.91f }, { 0.44f, 0.86f },
            { 0.22f, 0.85f }, { 0.08f, 0.71f }
        };
        PointF[] p = new PointF[pts.GetLength(0)];
        for (int i = 0; i < p.Length; i++) p[i] = new PointF(r.X + r.Width * pts[i, 0], r.Y + r.Height * pts[i, 1]);
        GraphicsPath chemin = new GraphicsPath();
        chemin.AddClosedCurve(p, 0.5f);
        return chemin;
    }

    static void BuddyPatate(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz)
    {
        GraphicsState etat = g.Save();
        using (Matrix mv = Mouvement(r, ex, t, animer, hz)) g.MultiplyTransform(mv);
        using (GraphicsPath sil = FormePatate(r))
        using (SolidBrush b = new SolidBrush(contour)) g.FillPath(b, sil);
        // Peau un peu plus petite : elle laisse un liseré de la couleur du contour (artiste en cours).
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height * 0.52f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(0.92f, 0.92f);
        g.TranslateTransform(-cx, -cy);
        using (GraphicsPath corps = FormePatate(r))
        using (SolidBrush b = new SolidBrush(PeauPatate)) g.FillPath(b, corps);
        GraphicsState relief = g.Save();
        using (GraphicsPath corps2 = FormePatate(r)) g.SetClip(corps2, CombineMode.Intersect);
        Ellipse(g, r, 0.30f, 0.62f, 0.85f, 0.55f, Color.FromArgb(80, OmbrePatate));   // ombre en bas à droite
        Ellipse(g, r, 0.17f, 0.22f, 0.30f, 0.11f, Color.FromArgb(120, EclatPatate));  // reflet en haut à gauche
        g.Restore(relief);
        Ellipse(g, r, 0.14f, 0.38f, 0.07f, 0.05f, TachePatate);   // « yeux » de patate
        Ellipse(g, r, 0.60f, 0.27f, 0.06f, 0.045f, TachePatate);
        Ellipse(g, r, 0.84f, 0.62f, 0.07f, 0.05f, TachePatate);
        Ellipse(g, r, 0.27f, 0.75f, 0.06f, 0.045f, TachePatate);
        Ellipse(g, r, 0.58f, 0.79f, 0.05f, 0.04f, TachePatate);

        bool ferme = ex == Expression.Dort || (animer && (t % 4.0) > 3.85);
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 0.34f : 0.66f, d = 0.13f;
            if (ex == Expression.Musique && !ferme)
            {
                // yeux serrés en chevrons « > < » pendant le headbang
                using (Pen p = new Pen(EncrePatate, Math.Max(1.5f, r.Width * 0.045f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    float sens = i == 0 ? 1f : -1f, ex0 = x - sens * 0.05f, ex1 = x + sens * 0.04f;
                    g.DrawLines(p, new PointF[] { new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.41f), new PointF(r.X + r.Width * ex1, r.Y + r.Height * 0.46f), new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.51f) });
                }
            }
            else if (ferme)
                using (Pen p = new Pen(EncrePatate, Math.Max(1.5f, r.Width * 0.04f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    // yeux fermés : arc vers le bas ; contents en musique : arc vers le haut
                    g.DrawArc(p, r.X + r.Width * (x - 0.065f), r.Y + r.Height * (ex == Expression.Dort ? 0.44f : 0.45f), r.Width * 0.13f, r.Height * 0.09f, ex == Expression.Dort ? 0 : 180, 180);
                }
            else
            {
                Ellipse(g, r, x - d / 2, 0.46f - d / 2, d, d, EncrePatate);
                Ellipse(g, r, x - d / 2 + 0.03f, 0.46f - d / 2 + 0.015f, 0.05f, 0.05f, Color.White);
            }
        }
        Ellipse(g, r, 0.17f, 0.57f, 0.13f, 0.08f, Color.FromArgb(150, JouePatate));
        Ellipse(g, r, 0.70f, 0.57f, 0.13f, 0.08f, Color.FromArgb(150, JouePatate));
        // Bouche : sourire au repos, ronde quand elle dort, ouverte quand elle parle ou chante.
        float ouverte = ex == Expression.Parle ? (animer ? (float)Math.Abs(Math.Sin(t * 12)) : 0.6f)
            : ex == Expression.Musique && animer ? (float)Math.Pow((1 - Math.Cos(2 * Math.PI * hz * t)) / 2, 2) : 0f;
        if (ex == Expression.Dort) Ellipse(g, r, 0.47f, 0.63f, 0.06f, 0.05f, EncrePatate);
        else if (ouverte > 0.08f) Ellipse(g, r, 0.43f, 0.61f, 0.14f, 0.03f + 0.10f * ouverte, EncrePatate);
        else
            using (Pen p = new Pen(EncrePatate, Math.Max(1.2f, r.Width * 0.035f)))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawArc(p, r.X + r.Width * 0.42f, r.Y + r.Height * 0.56f, r.Width * 0.16f, r.Height * 0.10f, 15, 150);
            }
        if (ex == Expression.Dort)
        {
            float o = animer ? (float)((t * 0.5) % 1.0) : 0.3f;
            using (SolidBrush z = new SolidBrush(Color.FromArgb((int)(240 * (1 - o)), EncrePatate)))
                g.DrawString("z", PoliceZ, z, r.X + r.Width * (0.72f + 0.05f * o), r.Y + r.Height * (0.20f - 0.05f * o));
        }
        g.Restore(etat);
    }

    // ---------- Mésange charbonnière (visage carré arrondi) : tête noire, joues blanches, ventre jaune à bande noire ----------
    static readonly Color TeteMesange = ColorTranslator.FromHtml("#1E2028");
    static readonly Color VentreMesange = ColorTranslator.FromHtml("#EBCB3B");
    static readonly Color AileMesange = ColorTranslator.FromHtml("#7E9AA6");
    static readonly Color BecMesange = ColorTranslator.FromHtml("#F2B13E");

    static GraphicsPath FormeMesange(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath();
        p.AddPath(Arrondi(new RectangleF(r.X + r.Width * 0.04f, r.Y + r.Height * 0.06f, r.Width * 0.92f, r.Height * 0.90f), r.Width * 0.26f), false);
        return p;
    }

    static void BuddyMesange(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz)
    {
        GraphicsState etat = g.Save();
        using (Matrix mv = Mouvement(r, ex, t, animer, hz)) g.MultiplyTransform(mv);
        using (GraphicsPath sil = FormeMesange(r))
        using (SolidBrush b = new SolidBrush(contour)) g.FillPath(b, sil);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height * 0.52f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(0.92f, 0.92f);
        g.TranslateTransform(-cx, -cy);
        GraphicsState corps = g.Save();
        using (GraphicsPath forme = FormeMesange(r))
        {
            using (SolidBrush b = new SolidBrush(VentreMesange)) g.FillPath(b, forme);
            g.SetClip(forme, CombineMode.Intersect);
        }
        Ellipse(g, r, -0.04f, 0.66f, 0.28f, 0.30f, AileMesange);        // ailes, de chaque côté du ventre
        Ellipse(g, r, 0.76f, 0.66f, 0.28f, 0.30f, AileMesange);
        using (GraphicsPath tete = Arrondi(new RectangleF(r.X - r.Width * 0.02f, r.Y - r.Height * 0.04f, r.Width * 1.04f, r.Height * 0.66f), r.Width * 0.22f))
        using (SolidBrush b = new SolidBrush(TeteMesange)) g.FillPath(b, tete);   // calotte et nuque noires
        using (GraphicsPath bande = Dessin.Arrondi(new RectangleF(r.X + r.Width * 0.455f, r.Y + r.Height * 0.52f, r.Width * 0.09f, r.Height * 0.46f), r.Width * 0.04f))
        using (SolidBrush b = new SolidBrush(TeteMesange)) g.FillPath(b, bande);    // bande noire du ventre
        Ellipse(g, r, 0.13f, 0.38f, 0.29f, 0.21f, Color.White);         // joues blanches
        Ellipse(g, r, 0.58f, 0.38f, 0.29f, 0.21f, Color.White);
        g.Restore(corps);

        bool ferme = ex == Expression.Dort || (animer && (t % 4.0) > 3.85);
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 0.30f : 0.70f;
            if (ex == Expression.Musique && !ferme)
            {
                using (Pen p = new Pen(Color.White, Math.Max(1.5f, r.Width * 0.045f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    float sens = i == 0 ? 1f : -1f, ex0 = x - sens * 0.05f, ex1 = x + sens * 0.04f;
                    g.DrawLines(p, new PointF[] { new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.25f), new PointF(r.X + r.Width * ex1, r.Y + r.Height * 0.30f), new PointF(r.X + r.Width * ex0, r.Y + r.Height * 0.35f) });
                }
            }
            else if (ferme)
                using (Pen p = new Pen(Color.White, Math.Max(1.5f, r.Width * 0.04f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawArc(p, r.X + r.Width * (x - 0.065f), r.Y + r.Height * (ex == Expression.Dort ? 0.27f : 0.28f), r.Width * 0.13f, r.Height * 0.09f, ex == Expression.Dort ? 0 : 180, 180);
                }
            else
            {
                Ellipse(g, r, x - 0.085f, 0.305f - 0.085f, 0.17f, 0.17f, Color.White);       // œil : blanc, pupille, reflet
                Ellipse(g, r, x - 0.05f, 0.305f - 0.05f, 0.10f, 0.10f, Color.Black);
                Ellipse(g, r, x - 0.02f, 0.305f - 0.045f, 0.04f, 0.04f, Color.White);
            }
        }
        // Bec : orange ; le bas descend quand elle parle ou chante.
        float ouverte = ex == Expression.Parle ? (animer ? (float)Math.Abs(Math.Sin(t * 12)) : 0.6f)
            : ex == Expression.Musique && animer ? (float)Math.Pow((1 - Math.Cos(2 * Math.PI * hz * t)) / 2, 2) : 0f;
        if (ex == Expression.Dort) ouverte = 0f;
        float haut = 0.40f, bas = 0.50f + 0.07f * ouverte;
        using (SolidBrush b = new SolidBrush(BecMesange))
        using (Pen bord = new Pen(Color.FromArgb(150, 120, 60, 10), 1f))
        {
            PointF[] sup = { new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * haut), new PointF(r.X + r.Width * 0.56f, r.Y + r.Height * haut), new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.53f) };
            if (ouverte > 0.08f)
            {
                PointF[] inf = { new PointF(r.X + r.Width * 0.45f, r.Y + r.Height * (0.53f + 0.03f * ouverte)), new PointF(r.X + r.Width * 0.55f, r.Y + r.Height * (0.53f + 0.03f * ouverte)), new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * (bas + 0.06f)) };
                g.FillPolygon(Brushes.Black, new PointF[] { new PointF(sup[0].X, sup[0].Y + r.Height * 0.06f), new PointF(sup[1].X, sup[1].Y + r.Height * 0.06f), new PointF(inf[2].X, inf[2].Y) });
                g.FillPolygon(b, inf);
                PointF[] supOuvert = { sup[0], sup[1], new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * (0.53f + 0.01f * ouverte)) };
                g.FillPolygon(b, supOuvert);
            }
            else { g.FillPolygon(b, sup); g.DrawPolygon(bord, sup); }
        }
        if (ex == Expression.Dort)
        {
            float o = animer ? (float)((t * 0.5) % 1.0) : 0.3f;
            using (SolidBrush z = new SolidBrush(Color.FromArgb((int)(240 * (1 - o)), Color.White)))
                g.DrawString("z", PoliceZ, z, r.X + r.Width * (0.72f + 0.05f * o), r.Y + r.Height * (0.12f - 0.05f * o));
        }
        g.Restore(etat);
    }

    // ---------- Buddies à personnages : campagnol, alapi, renard, griffon bruxellois, extraterrestre, viking ----------
    // Un personnage = une forme (silhouette de la fenêtre), un décor de visage dessiné avant les yeux, et des détails après (bec, mâchoire).
    // Les yeux, la bouche, le headbang, le sommeil et l'alerte sont communs : voir BuddyGenerique.
    public static readonly string[] Cles = { "tamia", "patate", "mesange", "campagnol", "alapi", "renard", "griffon", "alien", "viking" };

    public class Perso
    {
        public Func<RectangleF, GraphicsPath> Forme;
        public Action<Graphics, RectangleF> Fond;
        public Action<Graphics, RectangleF, float> Avant;   // après le visage ; reçoit l'ouverture de la bouche (0 à 1)
        public float Ecart = 0.20f, OeilY = 0.45f, OeilD = 0.13f, OeilH = 1f, BoucheY = 0.56f, ZX = 0.72f, ZY = 0.20f;
        public bool Bouche = true;                           // false : le personnage dessine sa bouche lui-même (Avant)
        public Color Encre = Color.FromArgb(40, 24, 14), Zed = Color.White, Anneau = Color.Empty;
    }

    static PointF Pt(RectangleF r, float x, float y) { return new PointF(r.X + r.Width * x, r.Y + r.Height * y); }

    static PointF[] Pts(RectangleF r, float[] xy)
    {
        PointF[] p = new PointF[xy.Length / 2];
        for (int i = 0; i < p.Length; i++) p[i] = Pt(r, xy[2 * i], xy[2 * i + 1]);
        return p;
    }

    static void Poly(Graphics g, RectangleF r, Color c, params float[] xy)
    {
        using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, Pts(r, xy));
    }

    static void Trace(Graphics g, RectangleF r, Color c, float epais, params float[] xy)
    {
        using (Pen p = new Pen(c, Math.Max(1f, epais)))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            g.DrawLines(p, Pts(r, xy));
        }
    }

    static GraphicsPath Rel(RectangleF r, float x, float y, float w, float h, float rayon)
    {
        return Arrondi(new RectangleF(r.X + r.Width * x, r.Y + r.Height * y, r.Width * w, r.Height * h), r.Width * rayon);
    }

    static void Remp(Graphics g, GraphicsPath p, Color c) { using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p); }

    static void Elp(GraphicsPath p, RectangleF r, float x, float y, float w, float h)
    {
        p.AddEllipse(r.X + r.Width * x, r.Y + r.Height * y, r.Width * w, r.Height * h);
    }

    // Les polygones d'une silhouette se dessinent dans le sens des aiguilles d'une montre (FillMode.Winding).
    static void Tri(GraphicsPath p, RectangleF r, params float[] xy) { p.AddPolygon(Pts(r, xy)); }

    // ----- Campagnol : tête ronde brun-gris, minuscules oreilles, grosses joues, moustaches -----
    static readonly Color PelageCampagnol = ColorTranslator.FromHtml("#8A6A4B");
    static readonly Color OmbreCampagnol = ColorTranslator.FromHtml("#6A4E36");
    static readonly Color CremeCampagnol = ColorTranslator.FromHtml("#DCCBAA");
    static readonly Color RoseCampagnol = ColorTranslator.FromHtml("#E39C97");

    static GraphicsPath FormeCampagnol(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.04f, 0.12f, 0.92f, 0.84f, 0.36f), false);
        Elp(p, r, 0.07f, 0.03f, 0.25f, 0.25f);
        Elp(p, r, 0.68f, 0.03f, 0.25f, 0.25f);
        return p;
    }

    static void FondCampagnol(Graphics g, RectangleF r)
    {
        Ellipse(g, r, 0.07f, 0.03f, 0.25f, 0.25f, OmbreCampagnol);
        Ellipse(g, r, 0.68f, 0.03f, 0.25f, 0.25f, OmbreCampagnol);
        Ellipse(g, r, 0.12f, 0.08f, 0.15f, 0.15f, RoseCampagnol);
        Ellipse(g, r, 0.73f, 0.08f, 0.15f, 0.15f, RoseCampagnol);
        using (GraphicsPath tete = Rel(r, 0.04f, 0.12f, 0.92f, 0.84f, 0.36f)) Remp(g, tete, PelageCampagnol);
        Ellipse(g, r, 0.10f, 0.50f, 0.40f, 0.42f, CremeCampagnol);
        Ellipse(g, r, 0.50f, 0.50f, 0.40f, 0.42f, CremeCampagnol);
        Ellipse(g, r, 0.13f, 0.56f, 0.12f, 0.07f, Color.FromArgb(110, RoseCampagnol));
        Ellipse(g, r, 0.75f, 0.56f, 0.12f, 0.07f, Color.FromArgb(110, RoseCampagnol));
        Ellipse(g, r, 0.44f, 0.49f, 0.12f, 0.08f, Color.FromArgb(120, 70, 70));
        float e = Math.Max(1f, r.Width * 0.02f);
        Trace(g, r, OmbreCampagnol, e, 0.31f, 0.56f, 0.07f, 0.51f);
        Trace(g, r, OmbreCampagnol, e, 0.31f, 0.60f, 0.05f, 0.60f);
        Trace(g, r, OmbreCampagnol, e, 0.31f, 0.64f, 0.08f, 0.69f);
        Trace(g, r, OmbreCampagnol, e, 0.69f, 0.56f, 0.93f, 0.51f);
        Trace(g, r, OmbreCampagnol, e, 0.69f, 0.60f, 0.95f, 0.60f);
        Trace(g, r, OmbreCampagnol, e, 0.69f, 0.64f, 0.92f, 0.69f);
    }

    static Perso Campagnol()
    {
        Perso p = new Perso();
        p.Forme = FormeCampagnol; p.Fond = FondCampagnol;
        p.Ecart = 0.20f; p.OeilY = 0.40f; p.OeilD = 0.12f; p.BoucheY = 0.58f;
        p.Encre = Color.FromArgb(34, 22, 14); p.Zed = CremeCampagnol;
        return p;
    }

    // ----- Alapi (oiseau de la famille des fourmiliers, Thamnophilidae) : gris ardoise, bavette noire, dessous roux, cercle oculaire bleu, bec crochu -----
    static readonly Color GrisAlapi = ColorTranslator.FromHtml("#66727F");
    static readonly Color AileAlapi = ColorTranslator.FromHtml("#4B5561");
    static readonly Color NoirAlapi = ColorTranslator.FromHtml("#1F2329");
    static readonly Color RouxAlapi = ColorTranslator.FromHtml("#B5683B");
    static readonly Color BecAlapi = ColorTranslator.FromHtml("#3B424A");
    static readonly Color CercleAlapi = ColorTranslator.FromHtml("#8CC8E8");

    static GraphicsPath FormeAlapi(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.06f, 0.12f, 0.88f, 0.84f, 0.38f), false);
        Tri(p, r, 0.34f, 0.20f, 0.40f, 0.02f, 0.48f, 0.12f, 0.58f, 0.0f, 0.64f, 0.20f);   // petite huppe
        return p;
    }

    static void FondAlapi(Graphics g, RectangleF r)
    {
        using (GraphicsPath corps = FormeAlapi(r))
        {
            Remp(g, corps, GrisAlapi);
            GraphicsState etat = g.Save();
            g.SetClip(corps, CombineMode.Intersect);
            Ellipse(g, r, -0.05f, 0.64f, 1.10f, 0.50f, RouxAlapi);
            Ellipse(g, r, -0.12f, 0.42f, 0.30f, 0.52f, AileAlapi);
            Ellipse(g, r, 0.82f, 0.42f, 0.30f, 0.52f, AileAlapi);
            Ellipse(g, r, 0.04f, 0.54f, 0.07f, 0.06f, Color.White);
            Ellipse(g, r, 0.07f, 0.68f, 0.07f, 0.06f, Color.White);
            Ellipse(g, r, 0.89f, 0.54f, 0.07f, 0.06f, Color.White);
            Ellipse(g, r, 0.86f, 0.68f, 0.07f, 0.06f, Color.White);
            using (GraphicsPath bavette = Rel(r, 0.31f, 0.60f, 0.38f, 0.34f, 0.16f)) Remp(g, bavette, NoirAlapi);
            g.Restore(etat);
        }
    }

    static void AvantAlapi(Graphics g, RectangleF r, float o)
    {
        // Bec : la mandature du haut est crochue ; le bas descend quand l'oiseau parle ou chante.
        if (o > 0.08f)
        {
            Poly(g, r, Color.FromArgb(120, 30, 40), 0.46f, 0.52f, 0.54f, 0.52f, 0.5f, 0.62f + 0.07f * o);
            Poly(g, r, BecAlapi, 0.465f, 0.54f + 0.07f * o, 0.535f, 0.54f + 0.07f * o, 0.5f, 0.62f + 0.07f * o);
        }
        Poly(g, r, BecAlapi, 0.43f, 0.39f, 0.57f, 0.39f, 0.53f, 0.53f, 0.50f, 0.58f, 0.47f, 0.53f);
        Poly(g, r, Color.FromArgb(70, 255, 255, 255), 0.46f, 0.41f, 0.50f, 0.41f, 0.49f, 0.47f);
    }

    static Perso Alapi()
    {
        Perso p = new Perso();
        p.Forme = FormeAlapi; p.Fond = FondAlapi; p.Avant = AvantAlapi; p.Bouche = false;
        p.Ecart = 0.21f; p.OeilY = 0.30f; p.OeilD = 0.10f; p.Anneau = CercleAlapi;
        p.Encre = Color.Black; p.Zed = Color.White; p.ZY = 0.10f;
        return p;
    }

    // ----- Renard : roux, oreilles pointues à bout sombre, joues et museau crème -----
    static readonly Color PelageRenard = ColorTranslator.FromHtml("#E2702A");
    static readonly Color CremeRenard = ColorTranslator.FromHtml("#F8EBDD");
    static readonly Color SombreRenard = ColorTranslator.FromHtml("#3B2A24");

    static GraphicsPath FormeRenard(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.06f, 0.20f, 0.88f, 0.76f, 0.30f), false);
        Tri(p, r, 0.06f, 0.34f, 0.12f, 0.0f, 0.40f, 0.22f);
        Tri(p, r, 0.60f, 0.22f, 0.88f, 0.0f, 0.94f, 0.34f);
        return p;
    }

    static void FondRenard(Graphics g, RectangleF r)
    {
        Poly(g, r, PelageRenard, 0.06f, 0.34f, 0.12f, 0.0f, 0.40f, 0.22f);
        Poly(g, r, PelageRenard, 0.60f, 0.22f, 0.88f, 0.0f, 0.94f, 0.34f);
        Poly(g, r, SombreRenard, 0.096f, 0.136f, 0.12f, 0.0f, 0.232f, 0.088f);
        Poly(g, r, SombreRenard, 0.768f, 0.088f, 0.88f, 0.0f, 0.904f, 0.136f);
        Poly(g, r, CremeRenard, 0.13f, 0.31f, 0.15f, 0.13f, 0.29f, 0.22f);
        Poly(g, r, CremeRenard, 0.71f, 0.22f, 0.85f, 0.13f, 0.87f, 0.31f);
        using (GraphicsPath tete = Rel(r, 0.06f, 0.20f, 0.88f, 0.76f, 0.30f))
        {
            Remp(g, tete, PelageRenard);
            GraphicsState etat = g.Save();
            g.SetClip(tete, CombineMode.Intersect);
            Ellipse(g, r, -0.02f, 0.52f, 0.54f, 0.50f, CremeRenard);
            Ellipse(g, r, 0.48f, 0.52f, 0.54f, 0.50f, CremeRenard);
            Ellipse(g, r, 0.33f, 0.40f, 0.34f, 0.52f, CremeRenard);
            g.Restore(etat);
        }
        Ellipse(g, r, 0.44f, 0.53f, 0.12f, 0.09f, SombreRenard);
        Ellipse(g, r, 0.47f, 0.54f, 0.04f, 0.02f, Color.FromArgb(150, 255, 255, 255));
    }

    static Perso Renard()
    {
        Perso p = new Perso();
        p.Forme = FormeRenard; p.Fond = FondRenard;
        p.Ecart = 0.20f; p.OeilY = 0.38f; p.OeilD = 0.12f; p.BoucheY = 0.63f;
        p.Encre = Color.FromArgb(40, 24, 18); p.Zed = CremeRenard; p.ZY = 0.14f;
        return p;
    }

    // ----- Griffon bruxellois : poil roux broussailleux, masque noir, barbe, et ses deux canines du bas qui dépassent -----
    static readonly Color PoilGriffon = ColorTranslator.FromHtml("#2B2B2E");
    static readonly Color BarbeGriffon = ColorTranslator.FromHtml("#1A1A1C");
    static readonly Color OreilleGriffon = ColorTranslator.FromHtml("#101012");
    static readonly Color MasqueGriffon = ColorTranslator.FromHtml("#050505");

    static GraphicsPath FormeGriffon(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.08f, 0.14f, 0.84f, 0.82f, 0.30f), false);
        Tri(p, r, 0.05f, 0.36f, 0.08f, 0.04f, 0.34f, 0.20f);
        Tri(p, r, 0.66f, 0.20f, 0.92f, 0.04f, 0.95f, 0.36f);
        Elp(p, r, 0.14f, 0.60f, 0.72f, 0.38f);
        return p;
    }

    static void FondGriffon(Graphics g, RectangleF r)
    {
        Poly(g, r, OreilleGriffon, 0.05f, 0.36f, 0.08f, 0.04f, 0.34f, 0.20f);
        Poly(g, r, OreilleGriffon, 0.66f, 0.20f, 0.92f, 0.04f, 0.95f, 0.36f);
        Poly(g, r, Color.FromArgb(120, 190, 110, 90), 0.10f, 0.30f, 0.11f, 0.11f, 0.25f, 0.20f);
        Poly(g, r, Color.FromArgb(120, 190, 110, 90), 0.75f, 0.20f, 0.89f, 0.11f, 0.90f, 0.30f);
        using (GraphicsPath tete = Rel(r, 0.08f, 0.14f, 0.84f, 0.82f, 0.30f)) Remp(g, tete, PoilGriffon);
        Ellipse(g, r, 0.14f, 0.52f, 0.72f, 0.46f, BarbeGriffon);
        Ellipse(g, r, 0.18f, 0.80f, 0.14f, 0.16f, BarbeGriffon);
        Ellipse(g, r, 0.68f, 0.80f, 0.14f, 0.16f, BarbeGriffon);
        Ellipse(g, r, 0.30f, 0.46f, 0.40f, 0.30f, MasqueGriffon);
        Ellipse(g, r, 0.41f, 0.46f, 0.18f, 0.10f, Color.FromArgb(10, 8, 6));
        Ellipse(g, r, 0.46f, 0.475f, 0.06f, 0.03f, Color.FromArgb(150, 200, 200, 200));
        Poly(g, r, OreilleGriffon, 0.16f, 0.27f, 0.40f, 0.25f, 0.41f, 0.29f, 0.17f, 0.31f);   // sourcils broussailleux
        Poly(g, r, OreilleGriffon, 0.60f, 0.25f, 0.84f, 0.27f, 0.83f, 0.31f, 0.59f, 0.29f);
    }

    static void AvantGriffon(Graphics g, RectangleF r, float o)
    {
        float j = 0.07f * o;   // la mâchoire descend quand il parle
        if (o > 0.08f) Ellipse(g, r, 0.37f, 0.64f, 0.26f, 0.03f + 0.12f * o, Color.FromArgb(140, 40, 52));
        using (GraphicsPath levre = Rel(r, 0.33f, 0.685f + j, 0.34f, 0.075f, 0.03f)) Remp(g, levre, Color.FromArgb(96, 52, 38));
        Poly(g, r, Color.White, 0.350f, 0.695f + j, 0.372f, 0.595f + j, 0.396f, 0.695f + j);   // canines : pointes vers le haut, devant le museau
        Poly(g, r, Color.White, 0.604f, 0.695f + j, 0.628f, 0.595f + j, 0.650f, 0.695f + j);
    }

    static Perso Griffon()
    {
        Perso p = new Perso();
        p.Forme = FormeGriffon; p.Fond = FondGriffon; p.Avant = AvantGriffon; p.Bouche = false;
        p.Ecart = 0.22f; p.OeilY = 0.37f; p.OeilD = 0.15f;
        p.Encre = Color.FromArgb(24, 14, 8); p.Zed = Color.FromArgb(240, 214, 190); p.ZY = 0.10f;
        return p;
    }

    // ----- Extraterrestre : tête verte en poire, grands yeux noirs, deux antennes -----
    static readonly Color PeauAlien = ColorTranslator.FromHtml("#7FD15B");
    static readonly Color OmbreAlien = ColorTranslator.FromHtml("#2F7A2C");
    static readonly Color LueurAlien = ColorTranslator.FromHtml("#FFD84D");

    static GraphicsPath FormeAlien(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.04f, 0.14f, 0.92f, 0.84f, 0.42f), false);
        Tri(p, r, 0.22f, 0.10f, 0.26f, 0.10f, 0.36f, 0.22f, 0.30f, 0.22f);
        Tri(p, r, 0.74f, 0.10f, 0.78f, 0.10f, 0.70f, 0.22f, 0.64f, 0.22f);
        Elp(p, r, 0.15f, 0.0f, 0.14f, 0.14f);
        Elp(p, r, 0.71f, 0.0f, 0.14f, 0.14f);
        return p;
    }

    static void FondAlien(Graphics g, RectangleF r)
    {
        float e = Math.Max(1.5f, r.Width * 0.035f);
        Trace(g, r, OmbreAlien, e, 0.31f, 0.21f, 0.22f, 0.09f);
        Trace(g, r, OmbreAlien, e, 0.69f, 0.21f, 0.78f, 0.09f);
        Ellipse(g, r, 0.15f, 0.0f, 0.14f, 0.14f, LueurAlien);
        Ellipse(g, r, 0.71f, 0.0f, 0.14f, 0.14f, LueurAlien);
        using (GraphicsPath tete = Rel(r, 0.04f, 0.14f, 0.92f, 0.84f, 0.42f))
        {
            Remp(g, tete, PeauAlien);
            GraphicsState etat = g.Save();
            g.SetClip(tete, CombineMode.Intersect);
            Ellipse(g, r, 0.20f, 0.60f, 0.90f, 0.60f, Color.FromArgb(55, OmbreAlien));
            g.Restore(etat);
        }
        Ellipse(g, r, 0.18f, 0.19f, 0.34f, 0.10f, Color.FromArgb(80, 255, 255, 255));
        Ellipse(g, r, 0.45f, 0.205f, 0.03f, 0.025f, OmbreAlien);
        Ellipse(g, r, 0.52f, 0.205f, 0.03f, 0.025f, OmbreAlien);
        Ellipse(g, r, 0.46f, 0.56f, 0.025f, 0.03f, OmbreAlien);
        Ellipse(g, r, 0.515f, 0.56f, 0.025f, 0.03f, OmbreAlien);
    }

    static Perso Alien()
    {
        Perso p = new Perso();
        p.Forme = FormeAlien; p.Fond = FondAlien;
        p.Ecart = 0.21f; p.OeilY = 0.42f; p.OeilD = 0.20f; p.OeilH = 1.3f; p.BoucheY = 0.64f;
        p.Encre = Color.FromArgb(8, 16, 12); p.Zed = Color.White; p.ZY = 0.16f;
        return p;
    }

    // ----- Viking : casque à cornes asymétriques (une grande recourbée, une petite droite), grande barbe blonde tressée, nez rosé -----
    static readonly Color PeauViking = ColorTranslator.FromHtml("#F1C9A0");
    static readonly Color BarbeViking = ColorTranslator.FromHtml("#D9962E");
    static readonly Color MoustacheViking = ColorTranslator.FromHtml("#E9B04A");
    static readonly Color CasqueViking = ColorTranslator.FromHtml("#9AA3AD");
    static readonly Color BordCasque = ColorTranslator.FromHtml("#69727C");
    static readonly Color CorneViking = ColorTranslator.FromHtml("#F3E9D2");

    static GraphicsPath FormeViking(RectangleF r)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        p.AddPath(Rel(r, 0.10f, 0.16f, 0.80f, 0.80f, 0.30f), false);
        // Corne gauche : grande, recourbée, le bout se replie vers la tête (twist).
        Tri(p, r, 0.14f, 0.40f, -0.02f, 0.34f, -0.04f, 0.14f, 0.04f, 0.0f, 0.18f, 0.06f, 0.22f, 0.26f);
        // Corne droite : plus petite et plus droite, pour casser la symétrie.
        Tri(p, r, 0.80f, 0.28f, 0.87f, 0.20f, 0.93f, 0.13f, 0.89f, 0.25f, 0.84f, 0.31f);
        return p;
    }

    static void FondViking(Graphics g, RectangleF r)
    {
        Poly(g, r, CorneViking, 0.14f, 0.40f, -0.02f, 0.34f, -0.04f, 0.14f, 0.04f, 0.0f, 0.18f, 0.06f, 0.22f, 0.26f);
        Poly(g, r, CorneViking, 0.80f, 0.28f, 0.87f, 0.20f, 0.93f, 0.13f, 0.89f, 0.25f, 0.84f, 0.31f);
        Trace(g, r, Color.FromArgb(120, 160, 130, 90), Math.Max(1f, r.Width * 0.02f), 0.08f, 0.32f, -0.01f, 0.14f);
        Trace(g, r, Color.FromArgb(120, 160, 130, 90), Math.Max(1f, r.Width * 0.02f), 0.86f, 0.27f, 0.91f, 0.16f);
        using (GraphicsPath tete = Rel(r, 0.10f, 0.16f, 0.80f, 0.80f, 0.30f))
        {
            Remp(g, tete, PeauViking);
            GraphicsState etat = g.Save();
            g.SetClip(tete, CombineMode.Intersect);
            Ellipse(g, r, 0.04f, 0.50f, 0.92f, 0.56f, BarbeViking);
            g.Restore(etat);
        }
        Ellipse(g, r, 0.22f, 0.52f, 0.30f, 0.14f, MoustacheViking);
        Ellipse(g, r, 0.48f, 0.52f, 0.30f, 0.14f, MoustacheViking);
        Ellipse(g, r, 0.16f, 0.80f, 0.12f, 0.17f, BarbeViking);          // tresses
        Ellipse(g, r, 0.72f, 0.80f, 0.12f, 0.17f, BarbeViking);
        Ellipse(g, r, 0.17f, 0.86f, 0.10f, 0.03f, Color.FromArgb(150, 120, 70, 20));
        Ellipse(g, r, 0.73f, 0.86f, 0.10f, 0.03f, Color.FromArgb(150, 120, 70, 20));
        using (GraphicsPath casque = Rel(r, 0.08f, 0.12f, 0.84f, 0.26f, 0.28f)) Remp(g, casque, CasqueViking);
        using (GraphicsPath bord = Rel(r, 0.08f, 0.31f, 0.84f, 0.07f, 0.03f)) Remp(g, bord, BordCasque);
        using (GraphicsPath nasal = Rel(r, 0.47f, 0.31f, 0.06f, 0.20f, 0.02f)) Remp(g, nasal, BordCasque);
        Ellipse(g, r, 0.17f, 0.33f, 0.03f, 0.03f, CorneViking);        // rivets
        Ellipse(g, r, 0.85f, 0.29f, 0.03f, 0.03f, CorneViking);
        Ellipse(g, r, 0.455f, 0.49f, 0.09f, 0.08f, Color.FromArgb(229, 154, 126));
        Ellipse(g, r, 0.16f, 0.46f, 0.11f, 0.06f, Color.FromArgb(90, 229, 130, 110));
        Ellipse(g, r, 0.73f, 0.46f, 0.11f, 0.06f, Color.FromArgb(90, 229, 130, 110));
    }

    static Perso Viking()
    {
        Perso p = new Perso();
        p.Forme = FormeViking; p.Fond = FondViking;
        p.Ecart = 0.19f; p.OeilY = 0.455f; p.OeilD = 0.10f; p.BoucheY = 0.62f;
        p.Encre = Color.FromArgb(46, 28, 14); p.Zed = Color.White; p.ZY = 0.10f;
        return p;
    }

    static Perso[] persos;
    static Perso[] Persos
    {
        get
        {
            if (persos == null) persos = new Perso[] { Campagnol(), Alapi(), Renard(), Griffon(), Alien(), Viking() };
            return persos;
        }
    }

    // Le visage commun : liseré de la couleur du contour, décor du personnage, yeux, bouche, détails, sommeil.
    static void BuddyGenerique(Graphics g, RectangleF r, Expression ex, double t, Color contour, bool animer, double hz, Perso p)
    {
        GraphicsState etat = g.Save();
        using (Matrix mv = Mouvement(r, ex, t, animer, hz)) g.MultiplyTransform(mv);
        using (GraphicsPath sil = p.Forme(r)) Remp(g, sil, contour);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height * 0.52f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(0.92f, 0.92f);
        g.TranslateTransform(-cx, -cy);
        p.Fond(g, r);

        bool ferme = ex == Expression.Dort || (animer && (t % 4.0) > 3.85);
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? 0.5f - p.Ecart : 0.5f + p.Ecart, d = p.OeilD * (ex == Expression.Alerte ? 1.12f : 1f), h = d * p.OeilH;
            if (ex == Expression.Musique && !ferme)
            {
                // yeux serrés en chevrons « > < » pendant le headbang
                using (Pen s = new Pen(p.Encre, Math.Max(1.5f, r.Width * 0.045f)))
                {
                    s.StartCap = LineCap.Round; s.EndCap = LineCap.Round; s.LineJoin = LineJoin.Round;
                    float sens = i == 0 ? 1f : -1f, ex0 = x - sens * 0.05f, ex1 = x + sens * 0.04f;
                    g.DrawLines(s, new PointF[] { Pt(r, ex0, p.OeilY - 0.05f), Pt(r, ex1, p.OeilY), Pt(r, ex0, p.OeilY + 0.05f) });
                }
            }
            else if (ferme)
                using (Pen s = new Pen(p.Encre, Math.Max(1.5f, r.Width * 0.04f)))
                {
                    s.StartCap = LineCap.Round; s.EndCap = LineCap.Round;
                    g.DrawArc(s, r.X + r.Width * (x - 0.065f), r.Y + r.Height * (p.OeilY + (ex == Expression.Dort ? -0.02f : -0.01f)), r.Width * 0.13f, r.Height * 0.09f, ex == Expression.Dort ? 0 : 180, 180);
                }
            else
            {
                if (p.Anneau.A > 0) Ellipse(g, r, x - d * 0.85f, p.OeilY - h * 0.85f, d * 1.7f, h * 1.7f, p.Anneau);
                Ellipse(g, r, x - d / 2, p.OeilY - h / 2, d, h, p.Encre);
                Ellipse(g, r, x - d / 2 + d * 0.22f, p.OeilY - h / 2 + h * 0.12f, d * 0.38f, d * 0.38f, Color.White);
            }
        }

        // Bouche : sourire au repos, ronde pendant le sommeil, ouverte quand il parle ou chante.
        float ouverte = ex == Expression.Parle ? (animer ? (float)Math.Abs(Math.Sin(t * 12)) : 0.6f)
            : ex == Expression.Musique && animer ? (float)Math.Pow((1 - Math.Cos(2 * Math.PI * hz * t)) / 2, 2) : 0f;
        if (p.Bouche)
        {
            if (ex == Expression.Dort) Ellipse(g, r, 0.47f, p.BoucheY + 0.07f, 0.06f, 0.05f, p.Encre);
            else if (ouverte > 0.08f) Ellipse(g, r, 0.43f, p.BoucheY + 0.05f, 0.14f, 0.03f + 0.10f * ouverte, p.Encre);
            else
                using (Pen s = new Pen(p.Encre, Math.Max(1.2f, r.Width * 0.035f)))
                {
                    s.StartCap = LineCap.Round; s.EndCap = LineCap.Round;
                    g.DrawArc(s, r.X + r.Width * 0.42f, r.Y + r.Height * p.BoucheY, r.Width * 0.16f, r.Height * 0.10f, 15, 150);
                }
        }
        if (p.Avant != null) p.Avant(g, r, ex == Expression.Dort ? 0f : ouverte);
        if (ex == Expression.Dort)
        {
            float o = animer ? (float)((t * 0.5) % 1.0) : 0.3f;
            using (SolidBrush z = new SolidBrush(Color.FromArgb((int)(240 * (1 - o)), p.Zed)))
                g.DrawString("z", PoliceZ, z, r.X + r.Width * (p.ZX + 0.05f * o), r.Y + r.Height * (p.ZY - 0.05f * o));
        }
        g.Restore(etat);
    }

    // ---------- Météo : codes WMO d'Open-Meteo, icônes dessinées en code, fond de bulle ----------
    // Genres : 0 dégagé, 1 éclaircies, 2 couvert, 3 brouillard, 4 pluie (bruine, averses), 5 neige, 6 orage.
    public static int GenreMeteo(int code)
    {
        if (code == 0) return 0;
        if (code <= 2) return 1;
        if (code == 3) return 2;
        if (code == 45 || code == 48) return 3;
        if ((code >= 71 && code <= 77) || code == 85 || code == 86) return 5;
        if (code >= 95) return 6;
        return 4;
    }

    public static string DecrireMeteo(int code)
    {
        switch (code)
        {
            case 0: return Lang.T("Ciel dégagé", "Clear sky", "Cielo despejado");
            case 1: return Lang.T("Plutôt dégagé", "Mainly clear", "Mayormente despejado");
            case 2: return Lang.T("Éclaircies", "Partly cloudy", "Parcialmente nublado");
            case 3: return Lang.T("Couvert", "Overcast", "Cubierto");
            case 45: case 48: return Lang.T("Brouillard", "Fog", "Niebla");
            case 51: case 53: case 55: return Lang.T("Bruine", "Drizzle", "Llovizna");
            case 56: case 57: return Lang.T("Bruine verglaçante", "Freezing drizzle", "Llovizna helada");
            case 61: return Lang.T("Pluie faible", "Light rain", "Lluvia débil");
            case 63: return Lang.T("Pluie", "Rain", "Lluvia");
            case 65: return Lang.T("Forte pluie", "Heavy rain", "Lluvia fuerte");
            case 66: case 67: return Lang.T("Pluie verglaçante", "Freezing rain", "Lluvia helada");
            case 71: return Lang.T("Neige faible", "Light snow", "Nieve débil");
            case 73: return Lang.T("Neige", "Snow", "Nieve");
            case 75: return Lang.T("Forte neige", "Heavy snow", "Nieve fuerte");
            case 77: return Lang.T("Grains de neige", "Snow grains", "Granos de nieve");
            case 80: case 81: case 82: return Lang.T("Averses", "Rain showers", "Chubascos");
            case 85: case 86: return Lang.T("Averses de neige", "Snow showers", "Chubascos de nieve");
            case 95: return Lang.T("Orage", "Thunderstorm", "Tormenta");
            case 96: case 97: case 99: return Lang.T("Orage et grêle", "Thunderstorm with hail", "Tormenta con granizo");
            default: return Lang.T("Météo inconnue", "Unknown weather", "Tiempo desconocido");
        }
    }

    static void Soleil(Graphics g, RectangleF r, float cx, float cy, float rayon, Color c)
    {
        float px = r.X + r.Width * cx, py = r.Y + r.Height * cy, ray = r.Width * rayon;
        using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, px - ray, py - ray, 2 * ray, 2 * ray);
        using (Pen p = new Pen(c, Math.Max(1.2f, ray * 0.18f)))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                g.DrawLine(p, px + ca * ray * 1.45f, py + sa * ray * 1.45f, px + ca * ray * 1.85f, py + sa * ray * 1.85f);
            }
        }
    }

    static void Lune(Graphics g, RectangleF r, float cx, float cy, float rayon, Color c)
    {
        float px = r.X + r.Width * cx, py = r.Y + r.Height * cy, ray = r.Width * rayon;
        using (GraphicsPath disque = new GraphicsPath())
        using (GraphicsPath creux = new GraphicsPath())
        {
            disque.AddEllipse(px - ray, py - ray, 2 * ray, 2 * ray);
            creux.AddEllipse(px - ray * 0.35f, py - ray * 1.15f, 2 * ray, 2 * ray);   // décalé : il creuse le croissant
            using (Region croissant = new Region(disque))
            using (SolidBrush b = new SolidBrush(c))
            {
                croissant.Exclude(creux);
                g.FillRegion(b, croissant);
            }
        }
    }

    // Trait simple entre deux points relatifs au carré r.
    static void TraitRel(Graphics g, RectangleF r, Color c, float e, float x1, float y1, float x2, float y2)
    {
        using (Pen p = new Pen(c, e))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            g.DrawLine(p, r.X + r.Width * x1, r.Y + r.Height * y1, r.X + r.Width * x2, r.Y + r.Height * y2);
        }
    }

    static void PointRel(Graphics g, RectangleF r, Color c, float x, float y, float d)
    {
        using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, r.X + r.Width * x - r.Width * d / 2, r.Y + r.Height * y - r.Width * d / 2, r.Width * d, r.Width * d);
    }

    // Nuage : une base arrondie et deux bosses, remplis d'un seul tenant (la transparence ne se cumule pas).
    static void Nuage(Graphics g, RectangleF r, float cx, float cy, float largeur, Color c)
    {
        float w = r.Width * largeur, x = r.X + r.Width * cx - w / 2, y = r.Y + r.Height * cy, h = w * 0.34f;
        using (GraphicsPath p = new GraphicsPath(FillMode.Winding))
        {
            p.AddArc(x, y, h, h, 90, 180);
            p.AddArc(x + w - h, y, h, h, 270, 180);
            p.CloseFigure();
            p.AddEllipse(x + w * 0.10f, y - h * 0.62f, w * 0.40f, w * 0.40f);
            p.AddEllipse(x + w * 0.36f, y - h * 1.05f, w * 0.50f, w * 0.50f);
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
    }

    // Icône météo dans un carré. gris : couleur des nuages (celle du thème) ; a : opacité de 0 à 255.
    public static void Meteo(Graphics g, RectangleF r, int code, bool jour, Color gris, int a)
    {
        int genre = GenreMeteo(code);
        Color soleil = Color.FromArgb(a, 255, 197, 61), lune = Color.FromArgb(a, 244, 232, 186), nuage = Color.FromArgb(a, gris), eau = Color.FromArgb(a, 96, 170, 235);
        float e = Math.Max(1.2f, r.Width * 0.045f);
        SmoothingMode ancien = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (genre == 0)
        {
            if (jour) Soleil(g, r, 0.5f, 0.5f, 0.20f, soleil); else Lune(g, r, 0.5f, 0.5f, 0.30f, lune);
        }
        else if (genre == 1)
        {
            if (jour) Soleil(g, r, 0.36f, 0.36f, 0.14f, soleil); else Lune(g, r, 0.36f, 0.36f, 0.20f, lune);
            Nuage(g, r, 0.58f, 0.62f, 0.62f, nuage);
        }
        else if (genre == 2)
        {
            Nuage(g, r, 0.40f, 0.40f, 0.50f, Color.FromArgb(a * 2 / 3, gris));
            Nuage(g, r, 0.58f, 0.60f, 0.64f, nuage);
        }
        else
        {
            Nuage(g, r, 0.5f, 0.38f, 0.66f, nuage);
            if (genre == 3)
            {
                TraitRel(g, r, nuage, e, 0.20f, 0.70f, 0.80f, 0.70f);
                TraitRel(g, r, nuage, e, 0.30f, 0.80f, 0.70f, 0.80f);
                TraitRel(g, r, nuage, e, 0.20f, 0.90f, 0.80f, 0.90f);
            }
            else if (genre == 4)
            {
                TraitRel(g, r, eau, e, 0.36f, 0.64f, 0.31f, 0.82f);
                TraitRel(g, r, eau, e, 0.52f, 0.64f, 0.47f, 0.82f);
                TraitRel(g, r, eau, e, 0.68f, 0.64f, 0.63f, 0.82f);
            }
            else if (genre == 5)
            {
                PointRel(g, r, nuage, 0.33f, 0.72f, 0.09f);
                PointRel(g, r, nuage, 0.50f, 0.84f, 0.09f);
                PointRel(g, r, nuage, 0.67f, 0.72f, 0.09f);
            }
            else
            {
                PointF[] eclair = {
                    new PointF(r.X + r.Width * 0.52f, r.Y + r.Height * 0.56f), new PointF(r.X + r.Width * 0.40f, r.Y + r.Height * 0.76f),
                    new PointF(r.X + r.Width * 0.49f, r.Y + r.Height * 0.76f), new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.94f),
                    new PointF(r.X + r.Width * 0.64f, r.Y + r.Height * 0.70f), new PointF(r.X + r.Width * 0.54f, r.Y + r.Height * 0.70f),
                    new PointF(r.X + r.Width * 0.60f, r.Y + r.Height * 0.56f) };
                using (SolidBrush b = new SolidBrush(soleil)) g.FillPolygon(b, eclair);
            }
        }
        g.SmoothingMode = ancien;
    }

    // Fond de la bulle : une grande icône pâle près de l'en-tête, et l'ambiance (pluie, neige, brume, étoiles) sur toute la bulle.
    public static void FondMeteo(Graphics g, Rectangle bulle, Rectangle rangee, int code, bool jour, Color gris, float k, int decalageDroite)
    {
        GraphicsState etat = g.Save();
        g.SetClip(bulle, CombineMode.Intersect);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int genre = GenreMeteo(code);
        if (genre == 4 || genre == 6)
            using (Pen p = new Pen(Color.FromArgb(26, 96, 170, 235), Math.Max(1f, k * 1.2f)))
                for (float x = bulle.X; x < bulle.Right + bulle.Height * 0.25f; x += 15 * k)
                    g.DrawLine(p, x, bulle.Y, x - bulle.Height * 0.25f, bulle.Bottom);
        if (genre == 5 || (genre == 0 && !jour))
        {
            Color c = genre == 5 ? Color.FromArgb(70, gris) : Color.FromArgb(90, 244, 232, 186);
            using (SolidBrush b = new SolidBrush(c))
                for (int i = 0; i < 26; i++)
                {
                    float x = bulle.X + ((i * 73) % 97) / 97f * bulle.Width, y = bulle.Y + ((i * 41) % 89) / 89f * bulle.Height;
                    float d = (1 + i % 3) * k * (genre == 5 ? 1.1f : 0.8f);
                    g.FillEllipse(b, x, y, d, d);
                }
        }
        if (genre == 3)
            using (Pen p = new Pen(Color.FromArgb(22, gris), Math.Max(2f, 5 * k)))
                for (int i = 1; i <= 3; i++) g.DrawLine(p, bulle.X, bulle.Y + bulle.Height * i / 4f, bulle.Right, bulle.Y + bulle.Height * i / 4f);
        float taille = rangee.Height * 1.15f;
        Meteo(g, new RectangleF(bulle.Right - decalageDroite - taille * 1.05f, rangee.Y + (rangee.Height - taille) / 2f, taille, taille), code, jour, gris, 62);
        g.Restore(etat);
    }

    // Icône près de l'horloge : le buddy choisi sur une tuile à la couleur d'accentuation (ambre quand un exercice attend).
    public static Icon Icone(Color fond, bool pied)
    {
        using (Bitmap image = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (Espece == 0) Tamia(g, new RectangleF(1, 1, 30, 30), pied ? Expression.Alerte : Expression.Repos, 0, fond, false);
                else Buddy(g, new RectangleF(1, 1, 30, 30), pied ? Expression.Alerte : Expression.Repos, 0, fond, false);
            }
            return Icon.FromHandle(image.GetHicon());
        }
    }
}

// ---------- Musique : Spotify ----------
enum Commande { Precedent, LecturePause, Suivant }

static class Spotify
{
    // null si Spotify n'est pas lancé ; sinon le titre de sa fenêtre principale, même cachée
    // dans la zone de notification : « Artiste - Titre » en lecture, « Spotify Premium » à l'arrêt.
    public static string TitreFenetre(out IntPtr fenetre)
    {
        fenetre = IntPtr.Zero;
        List<uint> pids = new List<uint>();
        foreach (Process p in Process.GetProcessesByName("Spotify")) { pids.Add((uint)p.Id); p.Dispose(); }
        if (pids.Count == 0) return null;
        string trouve = "";
        IntPtr trouvee = IntPtr.Zero;
        Natif.EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
        {
            uint pid;
            Natif.GetWindowThreadProcessId(hWnd, out pid);
            if (!pids.Contains(pid)) return true;
            StringBuilder classe = new StringBuilder(256);
            Natif.GetClassName(hWnd, classe, classe.Capacity);
            if (!classe.ToString().StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return true;
            StringBuilder texte = new StringBuilder(512);
            Natif.GetWindowText(hWnd, texte, texte.Capacity);
            string titre = texte.ToString();
            if (titre.Length == 0) return true;
            if (titre.Contains(" - ")) { trouve = titre; trouvee = hWnd; return false; }
            if (trouve.Length == 0) { trouve = titre; trouvee = hWnd; }
            return true;
        }, IntPtr.Zero);
        fenetre = trouvee;
        return trouve;
    }

    public static void Ouvrir()
    {
        try { Process.Start("spotify:"); } catch { }
    }

    // Commande envoyée à la fenêtre de Spotify elle-même (WM_APPCOMMAND) : sans lui donner le focus
    // et sans toucher aux autres lecteurs ouverts.
    public static void Commander(Commande c)
    {
        IntPtr fenetre;
        if (TitreFenetre(out fenetre) == null)
        {
            if (c == Commande.LecturePause) Ouvrir();
            return;
        }
        if (fenetre == IntPtr.Zero) return;
        int code = c == Commande.Precedent ? 12 : c == Commande.Suivant ? 11 : 14; // APPCOMMAND_MEDIA_PREVIOUSTRACK, NEXTTRACK, PLAY_PAUSE
        Natif.PostMessage(fenetre, 0x0319, IntPtr.Zero, new IntPtr(code << 16));
    }
}

class EtatMusique
{
    // Chaque artiste reçoit toujours la même couleur de « pochette », tirée de son nom.
    static readonly string[] Teintes = {
        "#C2410C", "#B45309", "#4D7C0F", "#047857", "#0F766E", "#0E7490",
        "#1D4ED8", "#4338CA", "#7E22CE", "#A21CAF", "#BE123C"
    };

    public string Titre = "", Artiste = "";
    public bool Ouvert, EnLecture;
    public Color Teinte = Color.Gray;
    string cle;

    // Relit le titre de la fenêtre de Spotify ; renvoie vrai si quelque chose a changé.
    public bool MettreAJour()
    {
        IntPtr fenetre;
        string brut = Spotify.TitreFenetre(out fenetre);
        string c = brut ?? "\u0001";
        if (c == cle) return false;
        cle = c;
        Ouvert = brut != null;
        int sep = brut == null ? -1 : brut.IndexOf(" - ", StringComparison.Ordinal);
        if (brut == null) { Titre = Artiste = ""; EnLecture = false; }
        else if (sep >= 0)
        {
            Artiste = brut.Substring(0, sep);
            Titre = brut.Substring(sep + 3);
            Teinte = TeintePour(Artiste);
            EnLecture = true;
        }
        else if (brut.Length == 0 || brut.StartsWith("Spotify", StringComparison.Ordinal)) EnLecture = false; // pause : on garde le dernier titre
        else { Titre = brut; Artiste = ""; Teinte = TeintePour(brut); EnLecture = true; } // publicité, etc.
        return true;
    }

    public static Color TeintePour(string nom)
    {
        string cle = nom ?? "";
        int virgule = cle.IndexOf(", ", StringComparison.Ordinal);
        if (virgule > 0) cle = cle.Substring(0, virgule); // un featuring garde la couleur de l'artiste principal
        cle = cle.Trim().ToLowerInvariant();
        uint h = 2166136261;
        foreach (char ch in cle) { h ^= ch; h *= 16777619; }
        return ColorTranslator.FromHtml(Teintes[h % (uint)Teintes.Length]);
    }
}

// ---------- Données ----------
class Evenement
{
    public string Titre = "", Lieu = "", Agenda = "";
    public Color Couleur;
    public DateTime Debut, Fin; // heure locale
    public bool Journee;
}

class AgendaSource
{
    public string Nom = "", Adresse = "";
    public Color Couleur;
    public List<Evenement> Evenements = new List<Evenement>();
    public string Erreur;
}

// Les adresses secrètes donnent accès à tout l'agenda : elles sont chiffrées avec la protection
// des données de Windows (DPAPI), lisibles seulement par ton compte, sur ce poste.
static class Coffre
{
    static readonly string Dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WidgetAgenda");
    static readonly string Fichier = Path.Combine(Dossier, "agendas.dat");
    static readonly byte[] Complement = Encoding.UTF8.GetBytes("WidgetAgenda");
    static readonly string[] Couleurs = { "#3B82F6", "#22A355", "#E5484D", "#D98E04", "#8B5CF6", "#0EA5A4" };

    public static List<AgendaSource> Charger()
    {
        List<AgendaSource> liste = new List<AgendaSource>();
        try
        {
            if (!File.Exists(Fichier)) return liste;
            byte[] clair = ProtectedData.Unprotect(File.ReadAllBytes(Fichier), Complement, DataProtectionScope.CurrentUser);
            foreach (string ligne in Encoding.UTF8.GetString(clair).Split('\n'))
            {
                int t = ligne.IndexOf('\t');
                if (t <= 0) continue;
                AgendaSource a = new AgendaSource();
                a.Nom = ligne.Substring(0, t);
                a.Adresse = ligne.Substring(t + 1).Trim();
                liste.Add(a);
            }
        }
        catch { }
        Colorer(liste);
        return liste;
    }

    public static void Enregistrer(List<AgendaSource> liste)
    {
        StringBuilder texte = new StringBuilder();
        foreach (AgendaSource a in liste) texte.Append(a.Nom.Replace('\t', ' ')).Append('\t').Append(a.Adresse).Append('\n');
        byte[] chiffre = ProtectedData.Protect(Encoding.UTF8.GetBytes(texte.ToString()), Complement, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Dossier);
        File.WriteAllBytes(Fichier, chiffre);
        Colorer(liste);
    }

    static void Colorer(List<AgendaSource> liste)
    {
        for (int i = 0; i < liste.Count; i++) liste[i].Couleur = ColorTranslator.FromHtml(Couleurs[i % Couleurs.Length]);
    }
}

static class Telechargement
{
    public static string Lire(string adresse)
    {
        if (adresse.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) adresse = "https://" + adresse.Substring(9);
        HttpWebRequest requete = (HttpWebRequest)WebRequest.Create(adresse);
        requete.Timeout = 20000;
        requete.ReadWriteTimeout = 20000;
        requete.UserAgent = "WidgetAgenda";
        requete.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        requete.Proxy = WebRequest.GetSystemWebProxy();          // le proxy configuré sur le poste
        requete.Proxy.Credentials = CredentialCache.DefaultCredentials; // avec ta session Windows s'il demande une authentification
        string texte;
        using (HttpWebResponse reponse = (HttpWebResponse)requete.GetResponse())
        using (StreamReader lecteur = new StreamReader(reponse.GetResponseStream(), Encoding.UTF8))
            texte = lecteur.ReadToEnd();
        if (texte.IndexOf("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) < 0)
            throw new InvalidDataException(Lang.T("la page reçue n'est pas un agenda iCal (proxy ?)", "the page received is not an iCal calendar (proxy?)", "la página recibida no es un calendario iCal (¿proxy?)"));
        return texte;
    }

    // Téléchargement d'un texte quelconque (météo) : même proxy et même identification que l'agenda, sans contrôle iCal.
    // Pas de compression demandée : certains proxys d'entreprise abîment le flux gzip/deflate en l'inspectant,
    // ce qui casse la réponse (System.IO.InvalidDataException « longueur du bloc... »). Les réponses JSON ici
    // sont petites, l'absence de compression n'a pas d'impact sensible.
    public static string LireTexte(string adresse, int delai)
    {
        HttpWebRequest requete = (HttpWebRequest)WebRequest.Create(adresse);
        requete.Timeout = delai;
        requete.ReadWriteTimeout = delai;
        requete.UserAgent = "Tamia";
        requete.AutomaticDecompression = DecompressionMethods.None;
        requete.Proxy = WebRequest.GetSystemWebProxy();
        requete.Proxy.Credentials = CredentialCache.DefaultCredentials;
        using (HttpWebResponse reponse = (HttpWebResponse)requete.GetResponse())
        using (StreamReader lecteur = new StreamReader(reponse.GetResponseStream(), Encoding.UTF8))
            return lecteur.ReadToEnd();
    }

    // La cause en langage simple, pour un service qui n'est pas Google (météo).
    public static string DecrireService(Exception ex)
    {
        WebException we = ex as WebException;
        if (we == null) return Lang.T("réponse illisible", "unreadable answer", "respuesta ilegible");
        HttpWebResponse reponse = we.Response as HttpWebResponse;
        if (reponse != null)
        {
            if ((int)reponse.StatusCode == 407) return Lang.T("le proxy refuse la connexion", "the proxy refuses the connection", "el proxy rechaza la conexión");
            return Lang.T("erreur HTTP ", "HTTP error ", "error HTTP ") + (int)reponse.StatusCode;
        }
        if (we.Status == WebExceptionStatus.Timeout) return Lang.T("délai dépassé", "timed out", "tiempo agotado");
        return Lang.T("service injoignable (proxy ?)", "service unreachable (proxy?)", "servicio inaccesible (¿proxy?)");
    }

    public static bool EstPublique(string adresse)
    {
        return adresse.IndexOf("/public/", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static string Decrire(Exception ex, string adresse)
    {
        WebException we = ex as WebException;
        if (we == null) return ex.Message;
        HttpWebResponse reponse = we.Response as HttpWebResponse;
        if (reponse != null)
        {
            int code = (int)reponse.StatusCode;
            if (code == 407) return Lang.T("le proxy refuse la connexion", "the proxy refuses the connection", "el proxy rechaza la conexión");
            // Distinguer un refus de Google d'une page de blocage du proxy.
            string serveur = reponse.Headers["Server"] ?? "";
            bool google = reponse.Headers["alt-svc"] != null || serveur.IndexOf("ESF", StringComparison.Ordinal) >= 0
                || serveur.IndexOf("GSE", StringComparison.Ordinal) >= 0 || serveur.IndexOf("gws", StringComparison.Ordinal) >= 0
                || serveur.IndexOf("Google", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!google) return Lang.T("bloqué par le proxy (HTTP ", "blocked by the proxy (HTTP ", "bloqueado por el proxy (HTTP ") + code + ")";
            if ((code == 403 || code == 404) && EstPublique(adresse)) return Lang.T("adresse publique, il faut l'adresse secrète", "public address, the secret address is needed", "dirección pública, hace falta la dirección secreta");
            if (code == 403 || code == 404) return Lang.T("adresse refusée par Google", "address refused by Google", "dirección rechazada por Google");
            return Lang.T("erreur HTTP ", "HTTP error ", "error HTTP ") + code;
        }
        switch (we.Status)
        {
            case WebExceptionStatus.Timeout: return Lang.T("délai dépassé", "timed out", "tiempo agotado");
            case WebExceptionStatus.NameResolutionFailure: return Lang.T("Google injoignable (proxy ?)", "Google unreachable (proxy?)", "Google inaccesible (¿proxy?)");
            case WebExceptionStatus.ConnectFailure: return Lang.T("connexion refusée (proxy ?)", "connection refused (proxy?)", "conexión rechazada (¿proxy?)");
            default: return Lang.T("injoignable", "unreachable", "inaccesible");
        }
    }
}

// ---------- Lecture du format iCal (RFC 5545), récurrences comprises ----------
static class Ics
{
    class Propriete
    {
        public string Nom = "", Valeur = "";
        public Dictionary<string, string> Parametres = new Dictionary<string, string>();
    }

    class Brut
    {
        public Dictionary<string, Propriete> Props = new Dictionary<string, Propriete>();
        public List<Propriete> Exclusions = new List<Propriete>();
    }

    // Un instant tel qu'écrit dans le fichier : heure murale, fuseau, journée entière ou UTC.
    struct Moment
    {
        public DateTime Mural;
        public string Fuseau;
        public bool Journee, Utc;
    }

    // Les agendas Google donnent des fuseaux IANA ; Windows a ses propres noms.
    static readonly Dictionary<string, string> FuseauxWindows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Europe/Brussels", "Romance Standard Time" }, { "Europe/Paris", "Romance Standard Time" },
        { "Europe/Madrid", "Romance Standard Time" }, { "Europe/Copenhagen", "Romance Standard Time" },
        { "Europe/Amsterdam", "W. Europe Standard Time" }, { "Europe/Luxembourg", "W. Europe Standard Time" },
        { "Europe/Berlin", "W. Europe Standard Time" }, { "Europe/Zurich", "W. Europe Standard Time" },
        { "Europe/Rome", "W. Europe Standard Time" }, { "Europe/Vienna", "W. Europe Standard Time" },
        { "Europe/London", "GMT Standard Time" }, { "Europe/Dublin", "GMT Standard Time" }, { "Europe/Lisbon", "GMT Standard Time" },
        { "UTC", "UTC" }, { "Etc/UTC", "UTC" }, { "Etc/GMT", "UTC" }, { "GMT", "UTC" },
        { "America/New_York", "Eastern Standard Time" }, { "America/Indiana/Indianapolis", "US Eastern Standard Time" },
        { "America/Chicago", "Central Standard Time" }, { "America/Denver", "Mountain Standard Time" },
        { "America/Los_Angeles", "Pacific Standard Time" }, { "Asia/Tokyo", "Tokyo Standard Time" }
    };
    static readonly Dictionary<string, TimeZoneInfo> fuseaux = new Dictionary<string, TimeZoneInfo>();

    static TimeZoneInfo Fuseau(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        lock (fuseaux)
        {
            TimeZoneInfo tz;
            if (fuseaux.TryGetValue(id, out tz)) return tz;
            tz = null;
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch
            {
                string windows;
                if (FuseauxWindows.TryGetValue(id, out windows))
                    try { tz = TimeZoneInfo.FindSystemTimeZoneById(windows); } catch { }
            }
            fuseaux[id] = tz;
            return tz;
        }
    }

    static DateTime VersLocal(DateTime mural, Moment m)
    {
        if (m.Journee) return mural.Date;
        if (m.Utc) return DateTime.SpecifyKind(mural, DateTimeKind.Utc).ToLocalTime();
        TimeZoneInfo tz = Fuseau(m.Fuseau);
        if (tz == null) return mural; // heure « flottante » : prise telle quelle
        try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(mural, DateTimeKind.Unspecified), tz, TimeZoneInfo.Local); }
        catch (ArgumentException) { return mural; } // heure qui n'existe pas (passage à l'heure d'été)
    }

    static List<string> Deplier(string texte)
    {
        List<string> lignes = new List<string>();
        foreach (string brute in texte.Replace("\r\n", "\n").Split('\n'))
        {
            if (brute.Length > 0 && (brute[0] == ' ' || brute[0] == '\t') && lignes.Count > 0)
                lignes[lignes.Count - 1] += brute.Substring(1);
            else lignes.Add(brute.TrimEnd('\r'));
        }
        return lignes;
    }

    static Propriete LireLigne(string ligne)
    {
        bool guillemets = false;
        int i;
        for (i = 0; i < ligne.Length; i++)
        {
            char c = ligne[i];
            if (c == '"') guillemets = !guillemets;
            else if (c == ':' && !guillemets) break;
        }
        if (i >= ligne.Length) return null;
        Propriete p = new Propriete();
        p.Valeur = ligne.Substring(i + 1);
        string[] morceaux = ligne.Substring(0, i).Split(';');
        p.Nom = morceaux[0].Trim().ToUpperInvariant();
        for (int j = 1; j < morceaux.Length; j++)
        {
            int e = morceaux[j].IndexOf('=');
            if (e > 0) p.Parametres[morceaux[j].Substring(0, e).Trim().ToUpperInvariant()] = morceaux[j].Substring(e + 1).Trim();
        }
        return p;
    }

    static bool LireMoment(Propriete p, out Moment m)
    {
        m = new Moment();
        string v = p.Valeur.Trim(), type;
        if (v.Length < 8) return false;
        p.Parametres.TryGetValue("VALUE", out type);
        if (v.Length == 8 || string.Equals(type, "DATE", StringComparison.OrdinalIgnoreCase))
        {
            DateTime d;
            if (!DateTime.TryParseExact(v.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return false;
            m.Mural = d;
            m.Journee = true;
            return true;
        }
        m.Utc = v.EndsWith("Z", StringComparison.OrdinalIgnoreCase);
        DateTime t;
        if (!DateTime.TryParseExact(m.Utc ? v.Substring(0, v.Length - 1) : v, "yyyyMMdd'T'HHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return false;
        m.Mural = t;
        string tz;
        if (!m.Utc && p.Parametres.TryGetValue("TZID", out tz)) m.Fuseau = tz.Trim('"');
        return true;
    }

    static TimeSpan LireDuree(string v)
    {
        v = v.Trim();
        bool negatif = v.StartsWith("-");
        v = v.TrimStart('+', '-');
        TimeSpan t = TimeSpan.Zero;
        int n = 0;
        bool heures = false;
        for (int i = 1; i < v.Length; i++)
        {
            char c = v[i];
            if (char.IsDigit(c)) { n = n * 10 + (c - '0'); continue; }
            switch (c)
            {
                case 'T': heures = true; break;
                case 'W': t += TimeSpan.FromDays(7 * n); break;
                case 'D': t += TimeSpan.FromDays(n); break;
                case 'H': t += TimeSpan.FromHours(n); break;
                case 'M': if (heures) t += TimeSpan.FromMinutes(n); break;
                case 'S': t += TimeSpan.FromSeconds(n); break;
            }
            n = 0;
        }
        return negatif ? -t : t;
    }

    static string Texte(string v)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] == '\\' && i + 1 < v.Length)
            {
                char c = v[++i];
                sb.Append(c == 'n' || c == 'N' ? ' ' : c);
            }
            else sb.Append(v[i]);
        }
        return sb.ToString().Trim();
    }

    static string Valeur(Brut b, string nom)
    {
        Propriete p;
        return b.Props.TryGetValue(nom, out p) ? p.Valeur : "";
    }

    static string Cle(DateTime local) { return local.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture); }

    // Tous les événements qui touchent l'intervalle [debut, fin[ (heures locales).
    public static List<Evenement> Lire(string texte, DateTime debut, DateTime fin, string agenda, Color couleur)
    {
        List<Brut> bruts = new List<Brut>();
        Brut courant = null;
        int imbrication = 0; // alarmes et autres blocs à l'intérieur d'un événement
        foreach (string ligne in Deplier(texte))
        {
            if (ligne.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase))
            {
                string bloc = ligne.Substring(6).Trim().ToUpperInvariant();
                if (courant == null) { if (bloc == "VEVENT") { courant = new Brut(); imbrication = 0; } }
                else imbrication++;
                continue;
            }
            if (ligne.StartsWith("END:", StringComparison.OrdinalIgnoreCase))
            {
                if (courant == null) continue;
                if (imbrication > 0) imbrication--;
                else if (ligne.Substring(4).Trim().ToUpperInvariant() == "VEVENT") { bruts.Add(courant); courant = null; }
                continue;
            }
            if (courant == null || imbrication > 0) continue;
            Propriete p = LireLigne(ligne);
            if (p == null) continue;
            if (p.Nom == "EXDATE") courant.Exclusions.Add(p);
            else if (!courant.Props.ContainsKey(p.Nom)) courant.Props[p.Nom] = p;
        }

        // Occurrences déplacées ou modifiées (RECURRENCE-ID) : elles remplacent l'occurrence d'origine.
        Dictionary<string, bool> remplacees = new Dictionary<string, bool>();
        foreach (Brut b in bruts)
        {
            Propriete rid;
            Moment m;
            if (b.Props.TryGetValue("RECURRENCE-ID", out rid) && LireMoment(rid, out m))
                remplacees[Valeur(b, "UID") + "|" + Cle(VersLocal(m.Mural, m))] = true;
        }

        List<Evenement> sortie = new List<Evenement>();
        foreach (Brut b in bruts)
        {
            if (Valeur(b, "STATUS").Trim().ToUpperInvariant() == "CANCELLED") continue;
            Propriete pd;
            Moment md;
            if (!b.Props.TryGetValue("DTSTART", out pd) || !LireMoment(pd, out md)) continue;

            TimeSpan duree;
            Propriete pf;
            Moment mf;
            if (b.Props.TryGetValue("DTEND", out pf) && LireMoment(pf, out mf))
                duree = (mf.Journee == md.Journee && mf.Utc == md.Utc && mf.Fuseau == md.Fuseau)
                    ? mf.Mural - md.Mural : VersLocal(mf.Mural, mf) - VersLocal(md.Mural, md);
            else if (b.Props.TryGetValue("DURATION", out pf)) duree = LireDuree(pf.Valeur);
            else duree = md.Journee ? TimeSpan.FromDays(1) : TimeSpan.Zero;
            if (duree < TimeSpan.Zero) duree = TimeSpan.Zero;

            Evenement modele = new Evenement();
            modele.Titre = Texte(Valeur(b, "SUMMARY"));
            if (modele.Titre.Length == 0) modele.Titre = "(sans titre)";
            modele.Lieu = Texte(Valeur(b, "LOCATION"));
            modele.Agenda = agenda;
            modele.Couleur = couleur;
            modele.Journee = md.Journee;

            Propriete regle;
            if (!b.Props.TryGetValue("RRULE", out regle) || b.Props.ContainsKey("RECURRENCE-ID"))
            {
                Ajouter(sortie, modele, md.Mural, md, duree, debut, fin);
                continue;
            }

            Dictionary<string, bool> exclues = new Dictionary<string, bool>();
            foreach (Propriete ex in b.Exclusions)
                foreach (string v in ex.Valeur.Split(','))
                {
                    Propriete une = new Propriete();
                    une.Valeur = v;
                    une.Parametres = ex.Parametres;
                    Moment me;
                    if (LireMoment(une, out me)) exclues[Cle(VersLocal(me.Mural, me))] = true;
                }
            string uid = Valeur(b, "UID");
            foreach (DateTime occurrence in Occurrences(md, regle.Valeur, debut, fin))
            {
                string cle = Cle(VersLocal(occurrence, md));
                if (exclues.ContainsKey(cle) || remplacees.ContainsKey(uid + "|" + cle)) continue;
                Ajouter(sortie, modele, occurrence, md, duree, debut, fin);
            }
        }
        return sortie;
    }

    static void Ajouter(List<Evenement> sortie, Evenement modele, DateTime mural, Moment m, TimeSpan duree, DateTime debut, DateTime fin)
    {
        DateTime d = VersLocal(mural, m);
        DateTime f = m.Journee ? d + duree : VersLocal(mural + duree, m);
        bool touche = f > d ? (d < fin && f > debut) : (d >= debut && d < fin);
        if (!touche) return;
        Evenement e = new Evenement();
        e.Titre = modele.Titre; e.Lieu = modele.Lieu; e.Agenda = modele.Agenda; e.Couleur = modele.Couleur;
        e.Journee = modele.Journee; e.Debut = d; e.Fin = f;
        sortie.Add(e);
    }

    // ---------- Récurrences (RRULE) : journalière, hebdomadaire, mensuelle, annuelle ----------
    static List<KeyValuePair<int, DayOfWeek>> LireJours(string texte)
    {
        List<KeyValuePair<int, DayOfWeek>> jours = new List<KeyValuePair<int, DayOfWeek>>();
        if (string.IsNullOrEmpty(texte)) return jours;
        string[] codes = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };
        foreach (string brut in texte.Split(','))
        {
            string j = brut.Trim();
            if (j.Length < 2) continue;
            int indice = Array.IndexOf(codes, j.Substring(j.Length - 2));
            if (indice < 0) continue;
            int rang = 0;
            if (j.Length > 2) int.TryParse(j.Substring(0, j.Length - 2), out rang);
            jours.Add(new KeyValuePair<int, DayOfWeek>(rang, (DayOfWeek)indice));
        }
        return jours;
    }

    static List<int> Entiers(string texte)
    {
        List<int> liste = new List<int>();
        if (string.IsNullOrEmpty(texte)) return liste;
        foreach (string s in texte.Split(',')) { int n; if (int.TryParse(s.Trim(), out n)) liste.Add(n); }
        return liste;
    }

    static List<int> JoursDuMois(DateTime premier, List<KeyValuePair<int, DayOfWeek>> jours, List<int> joursDuMois, int jourDefaut)
    {
        int nb = DateTime.DaysInMonth(premier.Year, premier.Month);
        List<int> liste = new List<int>();
        if (jours.Count > 0)
        {
            foreach (KeyValuePair<int, DayOfWeek> j in jours)
            {
                List<int> memeJour = new List<int>();
                for (int k = 1; k <= nb; k++) if (premier.AddDays(k - 1).DayOfWeek == j.Value) memeJour.Add(k);
                if (j.Key == 0) liste.AddRange(memeJour);
                else if (j.Key > 0 && j.Key <= memeJour.Count) liste.Add(memeJour[j.Key - 1]);
                else if (j.Key < 0 && -j.Key <= memeJour.Count) liste.Add(memeJour[memeJour.Count + j.Key]);
            }
            if (joursDuMois.Count > 0) liste = liste.FindAll(delegate (int x) { return joursDuMois.Contains(x) || joursDuMois.Contains(x - nb - 1); });
        }
        else if (joursDuMois.Count > 0)
        {
            foreach (int j in joursDuMois) { int k = j > 0 ? j : nb + j + 1; if (k >= 1 && k <= nb) liste.Add(k); }
        }
        else if (jourDefaut <= nb) liste.Add(jourDefaut);
        liste.Sort();
        List<int> uniques = new List<int>();
        foreach (int x in liste) if (uniques.Count == 0 || uniques[uniques.Count - 1] != x) uniques.Add(x);
        return uniques;
    }

    // Heures murales des occurrences utiles pour l'intervalle demandé (dans le fuseau de l'événement).
    static List<DateTime> Occurrences(Moment depart, string texteRegle, DateTime debut, DateTime fin)
    {
        List<DateTime> resultat = new List<DateTime>();
        Dictionary<string, string> r = new Dictionary<string, string>();
        foreach (string morceau in texteRegle.Split(';'))
        {
            int e = morceau.IndexOf('=');
            if (e > 0) r[morceau.Substring(0, e).Trim().ToUpperInvariant()] = morceau.Substring(e + 1).Trim().ToUpperInvariant();
        }
        string freq, s;
        if (!r.TryGetValue("FREQ", out freq)) return resultat;
        int intervalle = 1, total = int.MaxValue;
        if (r.TryGetValue("INTERVAL", out s)) int.TryParse(s, out intervalle);
        if (intervalle < 1) intervalle = 1;
        if (r.TryGetValue("COUNT", out s) && !int.TryParse(s, out total)) total = int.MaxValue;
        DateTime limite = DateTime.MaxValue;
        if (r.TryGetValue("UNTIL", out s))
        {
            Propriete pu = new Propriete();
            pu.Valeur = s;
            Moment mu;
            if (LireMoment(pu, out mu)) limite = mu.Journee ? mu.Mural.Date.AddDays(1).AddTicks(-1) : VersLocal(mu.Mural, mu);
        }
        string texteJours, texteJoursMois, texteMois;
        r.TryGetValue("BYDAY", out texteJours);
        r.TryGetValue("BYMONTHDAY", out texteJoursMois);
        r.TryGetValue("BYMONTH", out texteMois);
        List<KeyValuePair<int, DayOfWeek>> jours = LireJours(texteJours);
        List<int> joursDuMois = Entiers(texteJoursMois), mois = Entiers(texteMois);

        DateTime d0 = depart.Mural;
        TimeSpan heure = d0.TimeOfDay;
        DateTime arret = fin.AddDays(2), plancher = debut.AddDays(-62); // marge pour les fuseaux et les longs événements
        int emises = 0, garde = 0;

        switch (freq)
        {
            case "DAILY":
                for (DateTime d = d0; garde++ < 60000; d = d.AddDays(intervalle))
                {
                    if (jours.Count > 0 && !jours.Exists(delegate (KeyValuePair<int, DayOfWeek> j) { return j.Value == d.DayOfWeek; })) continue;
                    if (!Emettre(resultat, d, depart, limite, arret, plancher, total, ref emises)) return resultat;
                }
                break;

            case "WEEKLY":
                {
                    DateTime lundi = d0.Date.AddDays(-(((int)d0.DayOfWeek + 6) % 7));
                    List<int> decalages = new List<int>();
                    if (jours.Count == 0) decalages.Add(((int)d0.DayOfWeek + 6) % 7);
                    else foreach (KeyValuePair<int, DayOfWeek> j in jours) { int dd = ((int)j.Value + 6) % 7; if (!decalages.Contains(dd)) decalages.Add(dd); }
                    decalages.Sort();
                    for (; garde++ < 60000; lundi = lundi.AddDays(7 * intervalle))
                        foreach (int dd in decalages)
                        {
                            DateTime d = lundi.AddDays(dd) + heure;
                            if (d < d0) continue;
                            if (!Emettre(resultat, d, depart, limite, arret, plancher, total, ref emises)) return resultat;
                        }
                }
                break;

            case "MONTHLY":
                for (DateTime m = new DateTime(d0.Year, d0.Month, 1); garde++ < 60000; m = m.AddMonths(intervalle))
                {
                    if (m.Year > 9000) break;
                    foreach (int j in JoursDuMois(m, jours, joursDuMois, d0.Day))
                    {
                        DateTime d = m.AddDays(j - 1) + heure;
                        if (d < d0) continue;
                        if (!Emettre(resultat, d, depart, limite, arret, plancher, total, ref emises)) return resultat;
                    }
                }
                break;

            case "YEARLY":
                for (int an = d0.Year; garde++ < 60000 && an < 9000; an += intervalle)
                {
                    List<int> lesMois = mois.Count > 0 ? new List<int>(mois) : new List<int>(new int[] { d0.Month });
                    lesMois.Sort();
                    foreach (int numero in lesMois)
                    {
                        if (numero < 1 || numero > 12) continue;
                        DateTime premier = new DateTime(an, numero, 1);
                        foreach (int j in JoursDuMois(premier, jours, joursDuMois, d0.Day))
                        {
                            DateTime d = premier.AddDays(j - 1) + heure;
                            if (d < d0) continue;
                            if (!Emettre(resultat, d, depart, limite, arret, plancher, total, ref emises)) return resultat;
                        }
                    }
                }
                break;
        }
        return resultat;
    }

    static bool Emettre(List<DateTime> resultat, DateTime d, Moment depart, DateTime limite, DateTime arret, DateTime plancher, int total, ref int emises)
    {
        if (emises >= total || d > arret) return false;
        if (VersLocal(d, depart) > limite) return false;
        emises++;
        if (d >= plancher) resultat.Add(d);
        return true;
    }
}

// ---------- Agenda : ce que le widget affiche ----------
class EtatAgenda
{
    public static CultureInfo Fr { get { return Lang.Culture; } }

    public List<AgendaSource> Agendas = new List<AgendaSource>();
    public DateTime MiseAJour = DateTime.MinValue, Prochaine = DateTime.MinValue, JourCharge = DateTime.MinValue;
    public bool Chargement;

    public bool RienDeLu { get { return MiseAJour == DateTime.MinValue; } }

    public string PremiereErreur
    {
        get
        {
            foreach (AgendaSource a in Agendas) if (a.Erreur != null) return a.Erreur;
            return null;
        }
    }

    // Aujourd'hui, demain, puis les jours du week-end qui vient pas encore affichés.
    public static List<KeyValuePair<string, DateTime>> Jours(DateTime maintenant)
    {
        DateTime aujourdhui = maintenant.Date, demain = aujourdhui.AddDays(1);
        List<KeyValuePair<string, DateTime>> jours = new List<KeyValuePair<string, DateTime>>();
        jours.Add(new KeyValuePair<string, DateTime>(Lang.T("Aujourd'hui", "Today", "Hoy"), aujourdhui));
        jours.Add(new KeyValuePair<string, DateTime>(Lang.T("Demain", "Tomorrow", "Mañana"), demain));
        DateTime samedi = aujourdhui.AddDays(((int)DayOfWeek.Saturday - (int)aujourdhui.DayOfWeek + 7) % 7);
        foreach (DateTime j in new DateTime[] { samedi, samedi.AddDays(1) })
            if (j > demain) jours.Add(new KeyValuePair<string, DateTime>(j.DayOfWeek == DayOfWeek.Saturday ? Lang.T("Samedi", "Saturday", "Sábado") : Lang.T("Dimanche", "Sunday", "Domingo"), j));
        return jours;
    }

    public List<Evenement> EvenementsDu(DateTime jour)
    {
        DateTime fin = jour.AddDays(1);
        List<Evenement> liste = new List<Evenement>();
        foreach (AgendaSource a in Agendas)
            foreach (Evenement e in a.Evenements)
                if (e.Fin > e.Debut ? (e.Debut < fin && e.Fin > jour) : (e.Debut >= jour && e.Debut < fin)) liste.Add(e);
        liste.Sort(delegate (Evenement x, Evenement y)
        {
            if (x.Journee != y.Journee) return x.Journee ? -1 : 1;
            int c = x.Debut.CompareTo(y.Debut);
            return c != 0 ? c : string.Compare(x.Titre, y.Titre, StringComparison.CurrentCulture);
        });
        return liste;
    }

    // Une ligne pour la pilule : « 14:00 Point PO », « En cours Réunion », « Demain 08:30 … ».
    public void Resume(out string principal, out string secondaire)
    {
        if (Agendas.Count == 0) { principal = Lang.T("Agenda", "Calendar", "Agenda"); secondaire = Lang.T("à configurer", "to set up", "por configurar"); return; }
        if (RienDeLu)
        {
            principal = Lang.T("Agenda", "Calendar", "Agenda");
            secondaire = Chargement || PremiereErreur == null ? Lang.T("chargement…", "loading…", "cargando…") : PremiereErreur;
            return;
        }
        DateTime maintenant = DateTime.Now;
        List<Evenement> aujourdhui = EvenementsDu(maintenant.Date);
        foreach (Evenement e in aujourdhui)
            if (!e.Journee && e.Debut <= maintenant && e.Fin > maintenant)
            { principal = Lang.T("En cours", "Ongoing", "En curso"); secondaire = e.Titre + Lang.T(", jusqu'à ", ", until ", ", hasta ") + e.Fin.ToString("HH:mm"); return; }
        foreach (Evenement e in aujourdhui)
            if (!e.Journee && e.Debut > maintenant)
            {
                int minutes = (int)Math.Ceiling((e.Debut - maintenant).TotalMinutes);
                principal = minutes < 60 ? Lang.T("Dans ", "In ", "En ") + minutes + " min" : e.Debut.ToString("HH:mm");
                secondaire = e.Titre;
                return;
            }
        foreach (Evenement e in EvenementsDu(maintenant.Date.AddDays(1)))
        {
            principal = Lang.T("Demain", "Tomorrow", "Mañana") + (e.Journee ? "" : " " + e.Debut.ToString("HH:mm"));
            secondaire = e.Titre;
            return;
        }
        principal = Lang.T("Agenda", "Calendar", "Agenda");
        secondaire = Lang.T("rien d'autre aujourd'hui ni demain", "nothing else today or tomorrow", "nada más hoy ni mañana");
    }

    public static string Details(Evenement e)
    {
        string quand = e.Journee ? Lang.T("Toute la journée", "All day", "Todo el día")
            : e.Debut.ToString("ddd d MMM HH:mm", Fr) + " – " + e.Fin.ToString(e.Fin.Date == e.Debut.Date ? "HH:mm" : "ddd d MMM HH:mm", Fr);
        return e.Titre + "\n" + quand + (e.Lieu.Length > 0 ? "\n" + e.Lieu : "") + "\n" + Lang.T("Agenda : ", "Calendar: ", "Agenda: ") + e.Agenda;
    }
}

// ---------- Rappels tibias ----------
class Exercice
{
    public int Id, SeriesDefaut, NombreDefaut, Series, Nombre;
    public string Nom = "", Consigne = "", Option = "", Unite = "";
    public bool ParPied, Actif = true;

    // « 3 × 30 », « 10 tenues de 5 s par pied », « 1 min par pied » ; moitié en mode première semaine.
    public string Repetitions(bool moitie)
    {
        int n = moitie ? Math.Max(1, (int)Math.Round(Nombre / 2.0)) : Nombre;
        string quantite = Unite == "s"
            ? (n >= 60 && n % 60 == 0 ? (n / 60) + " min" : n + " s")
            : n + (Unite.Length > 0 ? " " + Unite : "");
        return (Series > 1 ? Series + " × " : "") + quantite + (ParPied ? " par pied" : "");
    }
}

// Seul le minimum est gardé : faits et passés (avec la raison) des trois derniers jours,
// le temps de repérer des alertes trop souvent passées. Fichier %APPDATA%\WidgetBureau\tibias.txt
class Journal
{
    class Entree { public DateTime Quand; public bool Fait; public int Exercice; public string Raison = ""; }

    readonly string fichier = Path.Combine(Dossiers.Bureau, "tibias.txt");
    readonly List<Entree> entrees = new List<Entree>();

    public Journal()
    {
        try
        {
            if (File.Exists(fichier))
                foreach (string ligne in File.ReadAllLines(fichier))
                {
                    string[] p = ligne.Split('|');
                    DateTime quand;
                    if (p.Length < 3 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out quand)) continue;
                    Entree e = new Entree();
                    e.Quand = quand;
                    e.Fait = p[1] == "fait";
                    int.TryParse(p[2], out e.Exercice);
                    e.Raison = p.Length > 3 ? p[3] : "";
                    entrees.Add(e);
                }
        }
        catch { }
        Elaguer();
    }

    void Elaguer()
    {
        DateTime limite = DateTime.Today.AddDays(-2);
        entrees.RemoveAll(e => e.Quand < limite);
    }

    public void Ajouter(bool fait, int exercice, string raison)
    {
        Entree e = new Entree();
        e.Quand = DateTime.Now;
        e.Fait = fait;
        e.Exercice = exercice;
        e.Raison = raison ?? "";
        entrees.Add(e);
        Elaguer();
        try
        {
            Directory.CreateDirectory(Dossiers.Bureau);
            List<string> lignes = new List<string>();
            foreach (Entree x in entrees)
                lignes.Add(x.Quand.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture) + "|" + (x.Fait ? "fait" : "passe") + "|" + x.Exercice + "|" + x.Raison);
            File.WriteAllLines(fichier, lignes.ToArray());
        }
        catch { }
    }

    public int PassesDeSuite()
    {
        int n = 0;
        for (int i = entrees.Count - 1; i >= 0 && !entrees[i].Fait; i--) n++;
        return n;
    }

    public void TroisJours(out int total, out int passes)
    {
        Elaguer();
        total = entrees.Count;
        passes = entrees.FindAll(e => !e.Fait).Count;
    }
}

// Sons doux fabriqués à la volée (pas de fichier, fonctionne hors ligne).
static class Son
{
    public static readonly string[] Noms = { "Carillon", "Ding", "Goutte" };
    static SoundPlayer lecteur; // gardé en vie pendant la lecture

    public static void Jouer(int sorte, int volume)
    {
        if (volume <= 0) return;
        try
        {
            if (lecteur != null) lecteur.Dispose();
            lecteur = new SoundPlayer(new MemoryStream(Wav(Math.Max(0, Math.Min(Noms.Length - 1, sorte)), Math.Min(100, volume) / 100.0)));
            lecteur.Play();
        }
        catch { }
    }

    static byte[] Wav(int sorte, double volume)
    {
        const int taux = 22050;
        double duree = sorte == 0 ? 1.8 : sorte == 1 ? 1.2 : 0.4;
        int n = (int)(taux * duree);
        double gain = 0.5 * volume * volume, phase = 0;
        MemoryStream flux = new MemoryStream();
        BinaryWriter w = new BinaryWriter(flux);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(taux); w.Write(taux * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / taux, v;
            if (sorte == 0) v = 0.6 * Note(t, 1318.5, 0, 1.2) + 0.6 * Note(t, 1046.5, 0.22, 1.4); // carillon : mi puis do
            else if (sorte == 1) v = Note(t, 880, 0, 1.0);                                         // ding : un la
            else                                                                                     // goutte : glissé vers le grave
            {
                double f = 1150 - 550 * Math.Min(1, t / 0.12);
                phase += 2 * Math.PI * f / taux;
                v = Math.Sin(phase) * Math.Min(1, t / 0.004) * Math.Exp(-t * 11);
            }
            w.Write((short)(Math.Max(-1, Math.Min(1, v * gain)) * 32767));
        }
        w.Flush();
        return flux.ToArray();
    }

    // Note douce : attaque brève, extinction exponentielle, harmoniques légères.
    static double Note(double t, double f, double debut, double tenue)
    {
        if (t < debut) return 0;
        double u = t - debut, enveloppe = Math.Min(1, u / 0.006) * Math.Exp(-u * 3.5 / tenue);
        return enveloppe * (Math.Sin(2 * Math.PI * f * u) + 0.3 * Math.Sin(2 * Math.PI * 2.01 * f * u) + 0.1 * Math.Sin(2 * Math.PI * 3 * f * u)) / 1.4;
    }
}

enum VueTibias { Repos, Alerte, Raison, Douleur, Revoir }

class Tibias
{
    public static readonly int[] Intervalles = { 30, 45, 60, 90, 120 };

    public readonly List<Exercice> Exercices = new List<Exercice>();
    readonly Reglages r;
    readonly Journal journal = new Journal();

    public VueTibias Vue = VueTibias.Repos;
    public Exercice Courant;
    public bool Insiste;
    public DateTime PasserVisibleA = DateTime.MinValue, ForceJusqua = DateTime.MinValue;
    DateTime depart = DateTime.MinValue, dernierTic = DateTime.MinValue, pauseJusqua = DateTime.MinValue;
    DateTime? reporte;
    bool verrouille;

    public event Action Alerte, Change;

    public Tibias(Reglages reglages)
    {
        r = reglages;
        Exercices.Add(Nouveau(1, "Relevés de pointes assis",
            "Talons au sol, lève les pointes de pied le plus haut possible, tiens 2 s en haut, redescends lentement.",
            "Plus dur : un sac ou une veste posé sur le dessus des pieds.", 3, 30, "", false));
        Exercices.Add(Nouveau(2, "Pied court",
            "Assis, pied à plat : rapproche la base du gros orteil du talon sans plier les orteils, la voûte se creuse.",
            "", 1, 10, "tenues de 5 s", true));
        Exercices.Add(Nouveau(3, "Serviette et orteils",
            "Sous le bureau, froisse une serviette avec les orteils, ou fais-les travailler sans chaussures.",
            "", 1, 60, "s", true));
        Recharger();
    }

    static Exercice Nouveau(int id, string nom, string consigne, string option, int series, int nombre, string unite, bool parPied)
    {
        Exercice e = new Exercice();
        e.Id = id; e.Nom = nom; e.Consigne = consigne; e.Option = option;
        e.SeriesDefaut = series; e.NombreDefaut = nombre; e.Unite = unite; e.ParPied = parPied;
        return e;
    }

    public void Recharger()
    {
        foreach (Exercice e in Exercices)
        {
            e.Actif = r.Oui("Tib.Ex" + e.Id + ".Actif", true);
            e.Series = Math.Max(1, r.Entier("Tib.Ex" + e.Id + ".Series", e.SeriesDefaut));
            e.Nombre = Math.Max(1, r.Entier("Tib.Ex" + e.Id + ".Nombre", e.NombreDefaut));
        }
        Signaler();
    }

    // ---------- Réglages ----------
    public int Intervalle { get { int v = r.Entier("Tib.Intervalle", 60); return Array.IndexOf(Intervalles, v) >= 0 ? v : 60; } }
    public int HeureDebut { get { return Math.Max(0, Math.Min(23, r.Entier("Tib.Debut", 8))); } }
    public int HeureFin { get { return Math.Max(HeureDebut + 1, Math.Min(24, r.Entier("Tib.Fin", 17))); } }
    public string Jours { get { string j = r.Texte("Tib.Jours", "1111100"); return j.Length == 7 ? j : "1111100"; } } // lundi → dimanche
    public bool Muet { get { return r.Oui("Tib.Muet", false); } }

    // Mode première semaine : répétitions réduites de moitié, désactivé tout seul au bout de 7 jours.
    public bool Moitie
    {
        get
        {
            DateTime debut;
            if (!DateTime.TryParseExact(r.Texte("Tib.PremiereSemaine", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out debut)) return false;
            if ((DateTime.Today - debut).TotalDays < 7) return true;
            r.Definir("Tib.PremiereSemaine", "");
            return false;
        }
    }

    public bool ExercicesActifs { get { return Exercices.Exists(e => e.Actif); } }
    public bool EnAttente { get { return Vue == VueTibias.Alerte || Vue == VueTibias.Raison; } }
    public bool ForceDeplie { get { return EnAttente && DateTime.Now < ForceJusqua; } }
    public bool EnPause { get { return DateTime.Now < pauseJusqua; } }
    public bool EstActif { get { return ExercicesActifs && !EnPause && DansPlage(DateTime.Now); } }

    bool DansPlage(DateTime t)
    {
        return Jours[((int)t.DayOfWeek + 6) % 7] == '1' && t.Hour >= HeureDebut && t.Hour < HeureFin;
    }

    // ---------- Horloge (appelée chaque seconde) ----------
    public void Tic()
    {
        DateTime maintenant = DateTime.Now;
        bool reveil = dernierTic != DateTime.MinValue && (maintenant - dernierTic).TotalMinutes > 3;
        dernierTic = maintenant;
        if (reveil) Reprise(); // sortie de veille : le compteur repart
        if (verrouille) return;
        if (!DansPlage(maintenant))
        {
            depart = DateTime.MinValue;
            reporte = null;
            if (EnAttente) { Vue = VueTibias.Repos; Courant = null; Signaler(); }
            return;
        }
        if (depart == DateTime.MinValue || depart.Date != maintenant.Date) depart = maintenant;
        if (EnAttente) return;
        DateTime? p = Prochain();
        if (p.HasValue && maintenant >= p.Value) Declencher();
    }

    public DateTime? Prochain()
    {
        if (depart == DateTime.MinValue || !ExercicesActifs) return null;
        DateTime p = reporte.HasValue ? reporte.Value : depart.AddMinutes(Intervalle);
        if (p < pauseJusqua) p = pauseJusqua; // l'alerte tombée pendant la pause arrive à la fin de la pause
        return DansPlage(p) && p.Date == DateTime.Today ? p : (DateTime?)null;
    }

    public void Declencher()
    {
        Exercice e = Choisir();
        if (e == null) return;
        Courant = e;
        Insiste = journal.PassesDeSuite() >= 2;
        PasserVisibleA = Insiste ? DateTime.Now.AddSeconds(8) : DateTime.MinValue;
        Vue = VueTibias.Alerte;
        reporte = null;
        ForceJusqua = DateTime.Now.AddMinutes(3);
        Memoriser(e.Id);
        if (!Muet) Son.Jouer(r.Entier("Tib.Son", 0), r.Entier("Tib.Volume", 60));
        if (Alerte != null) Alerte();
        Signaler();
    }

    // ---------- Réponses à l'alerte ----------
    void Terminer()
    {
        depart = DateTime.Now;
        reporte = null;
        Courant = null;
        ForceJusqua = DateTime.MinValue;
    }

    public void Fait()
    {
        if (Courant != null) journal.Ajouter(true, Courant.Id, "");
        Terminer();
        Vue = VueTibias.Repos;
        Signaler();
    }

    public void PlusTard()
    {
        Courant = null;
        ForceJusqua = DateTime.MinValue;
        reporte = DateTime.Now.AddMinutes(10);
        Vue = VueTibias.Repos;
        Signaler();
    }

    public void Passer() { Vue = VueTibias.Raison; Signaler(); }
    public void RetourAlerte() { Vue = VueTibias.Alerte; Signaler(); }

    public void Raison(string raison)
    {
        if (Courant != null) journal.Ajouter(false, Courant.Id, raison);
        Terminer();
        if (raison == "douleur") Vue = VueTibias.Douleur;
        else ApresCarte();
        Signaler();
    }

    // Après « Compris », ou directement après un « Passer » : invitation à revoir le programme si besoin.
    void ApresCarte()
    {
        int total, passes;
        journal.TroisJours(out total, out passes);
        string aujourdhui = DateTime.Today.ToString("yyyy-MM-dd");
        if (total >= 6 && passes * 2 > total && r.Texte("Tib.Invitation", "") != aujourdhui)
        {
            Vue = VueTibias.Revoir;
            r.Definir("Tib.Invitation", aujourdhui);
        }
        else Vue = VueTibias.Repos;
    }

    public void Compris() { ApresCarte(); Signaler(); }
    public void Fermer() { Vue = VueTibias.Repos; Signaler(); }

    public bool PeutAlleger { get { return Array.IndexOf(Intervalles, Intervalle) < Intervalles.Length - 1; } }
    public int IntervalleSuivant { get { return Intervalles[Math.Min(Intervalles.Length - 1, Array.IndexOf(Intervalles, Intervalle) + 1)]; } }

    public void MoinsAlertes()
    {
        if (PeutAlleger) r.Definir("Tib.Intervalle", IntervalleSuivant);
        Vue = VueTibias.Repos;
        Signaler();
    }

    public void MoinsRepetitions()
    {
        foreach (Exercice e in Exercices)
        {
            e.Nombre = Math.Max(1, (int)Math.Round(e.Nombre * 0.7));
            r.Definir("Tib.Ex" + e.Id + ".Nombre", e.Nombre);
        }
        Vue = VueTibias.Repos;
        Signaler();
    }

    // ---------- Pause, verrouillage, veille ----------
    public DateTime FinPause { get { return pauseJusqua; } }

    public void Pause(DateTime jusqua)
    {
        pauseJusqua = jusqua;
        if (EnAttente) { Courant = null; ForceJusqua = DateTime.MinValue; Vue = VueTibias.Repos; }
        Signaler();
    }

    public void Reprendre()
    {
        pauseJusqua = DateTime.MinValue;
        reporte = null;
        if (DansPlage(DateTime.Now)) depart = DateTime.Now;
        Signaler();
    }

    public void Verrouillage(bool actif)
    {
        verrouille = actif;
        if (!actif) Reprise();
    }

    public void Reprise()
    {
        if (EnAttente) { Courant = null; ForceJusqua = DateTime.MinValue; Vue = VueTibias.Repos; }
        reporte = null;
        depart = DansPlage(DateTime.Now) ? DateTime.Now : DateTime.MinValue;
        Signaler();
    }

    void Signaler() { if (Change != null) Change(); }

    // ---------- Rotation des exercices ----------
    // Le suivant dans l'ordre, sauf s'il a été proposé lors des deux dernières alertes.
    public Exercice Choisir()
    {
        List<Exercice> actifs = Exercices.FindAll(e => e.Actif);
        if (actifs.Count == 0) return null;
        List<int> derniers = Derniers();
        int indice = derniers.Count > 0 ? actifs.FindIndex(e => e.Id == derniers[0]) : -1;
        for (int i = 1; i <= actifs.Count; i++)
        {
            Exercice e = actifs[(indice + i + actifs.Count) % actifs.Count];
            if (!derniers.Contains(e.Id)) return e;
        }
        return actifs[(indice + 1 + actifs.Count) % actifs.Count];
    }

    List<int> Derniers()
    {
        List<int> liste = new List<int>();
        foreach (string s in r.Texte("Tib.Derniers", "").Split(','))
        {
            int n;
            if (int.TryParse(s, out n) && !liste.Contains(n)) liste.Add(n);
        }
        return liste;
    }

    void Memoriser(int id)
    {
        List<int> liste = Derniers();
        liste.Remove(id);
        liste.Insert(0, id);
        if (liste.Count > 2) liste.RemoveRange(2, liste.Count - 2);
        r.Definir("Tib.Derniers", string.Join(",", liste.ConvertAll(x => x.ToString()).ToArray()));
    }

    // ---------- Ce qu'affiche le module au repos ----------
    public void Statut(out string principal, out string secondaire)
    {
        DateTime maintenant = DateTime.Now;
        if (!ExercicesActifs)
        {
            principal = "Aucun exercice activé";
            secondaire = "Active au moins un exercice dans les réglages des rappels.";
            return;
        }
        if (EnPause)
        {
            principal = "En pause " + (pauseJusqua.Date > maintenant.Date ? "jusqu'à demain" : "jusqu'à " + pauseJusqua.ToString("HH:mm"));
            secondaire = "Les rappels reprennent ensuite tout seuls.";
            return;
        }
        DateTime? p = Prochain();
        if (p.HasValue)
        {
            Exercice e = Choisir();
            principal = "Prochain rappel à " + p.Value.ToString("HH:mm");
            secondaire = e.Nom + ", " + e.Repetitions(Moitie) + (Moitie ? " (première semaine)" : "");
            return;
        }
        principal = DansPlage(maintenant) ? "Plus de rappel aujourd'hui" : "Pas de rappel en ce moment";
        secondaire = "Reprise " + ProchaineOuverture(maintenant) + ".";
    }

    string ProchaineOuverture(DateTime maintenant)
    {
        string[] noms = { "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi", "dimanche" };
        for (int d = 0; d < 8; d++)
        {
            DateTime jour = maintenant.Date.AddDays(d);
            if (d == 0 && jour.AddHours(HeureDebut) <= maintenant) continue;
            int indice = ((int)jour.DayOfWeek + 6) % 7;
            if (Jours[indice] != '1') continue;
            return (d == 0 ? "aujourd'hui" : d == 1 ? "demain" : noms[indice]) + " à " + HeureDebut + " h";
        }
        return "dès qu'un jour sera activé";
    }
}

// ---------- Météo (Open-Meteo : gratuit, sans clé ni compte) ----------
class Prevision { public DateTime Jour; public int Code; public double Min, Max; }

class Lieu
{
    public string Nom = "", Region = "", Pays = "";
    public double Lat, Lon;
    public string Libelle
    {
        get
        {
            string s = Nom;
            if (Region.Length > 0 && Region != Nom) s += ", " + Region;
            if (Pays.Length > 0) s += " (" + Pays + ")";
            return s;
        }
    }
}

class EtatMeteo
{
    public string Ville = "", Erreur;
    public double Lat, Lon, Temp, Vent;
    public int Code, Version;
    public bool Jour = true, Chargement;
    public List<Prevision> Previsions = new List<Prevision>();
    public DateTime MiseAJour = DateTime.MinValue, Prochaine = DateTime.MinValue;

    public bool Configuree { get { return Ville.Length > 0; } }
    public bool Pret { get { return MiseAJour != DateTime.MinValue; } }

    // Nouvelle ville : on oublie tout ; Version permet d'ignorer la réponse d'une requête partie avant le changement.
    public void Choisir(string ville, double lat, double lon)
    {
        Ville = ville; Lat = lat; Lon = lon;
        Version++;
        Chargement = false;
        MiseAJour = DateTime.MinValue; Prochaine = DateTime.MinValue;
        Erreur = null;
        Previsions = new List<Prevision>();
    }

    public string Adresse()
    {
        return "https://api.open-meteo.com/v1/forecast?latitude=" + Lat.ToString("0.####", CultureInfo.InvariantCulture)
            + "&longitude=" + Lon.ToString("0.####", CultureInfo.InvariantCulture)
            + "&current=temperature_2m,weather_code,is_day,wind_speed_10m"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=3";
    }

    static double Nombre(object o) { return o == null ? 0 : Convert.ToDouble(o, CultureInfo.InvariantCulture); }

    static string Texte(IDictionary<string, object> d, string cle)
    {
        object v;
        return d.TryGetValue(cle, out v) && v != null ? v.ToString() : "";
    }

    static List<object> Liste(object o)
    {
        List<object> l = new List<object>();
        foreach (object x in (System.Collections.IEnumerable)o) l.Add(x);
        return l;
    }

    public void Lire(string json)
    {
        IDictionary<string, object> racine = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        IDictionary<string, object> now = (IDictionary<string, object>)racine["current"];
        IDictionary<string, object> jours = (IDictionary<string, object>)racine["daily"];
        List<object> dates = Liste(jours["time"]), codes = Liste(jours["weather_code"]), mini = Liste(jours["temperature_2m_min"]), maxi = Liste(jours["temperature_2m_max"]);
        List<Prevision> liste = new List<Prevision>();
        for (int i = 0; i < dates.Count && i < codes.Count && i < mini.Count && i < maxi.Count; i++)
        {
            Prevision p = new Prevision();
            p.Jour = DateTime.ParseExact((string)dates[i], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            p.Code = (int)Math.Round(Nombre(codes[i]));
            p.Min = Nombre(mini[i]);
            p.Max = Nombre(maxi[i]);
            liste.Add(p);
        }
        Temp = Nombre(now["temperature_2m"]);
        Vent = Nombre(now["wind_speed_10m"]);
        Code = (int)Math.Round(Nombre(now["weather_code"]));
        Jour = Nombre(now["is_day"]) > 0;
        Previsions = liste;
        MiseAJour = DateTime.Now;
    }

    // Recherche d'une ville par son nom (API de géocodage d'Open-Meteo).
    public static List<Lieu> Chercher(string nom)
    {
        string langue = Lang.Code == 1 ? "en" : Lang.Code == 2 ? "es" : "fr";
        string json = Telechargement.LireTexte("https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(nom) + "&count=8&language=" + langue + "&format=json", 10000);
        IDictionary<string, object> racine = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        List<Lieu> lieux = new List<Lieu>();
        object brut;
        if (!racine.TryGetValue("results", out brut) || brut == null) return lieux;
        foreach (object o in Liste(brut))
        {
            IDictionary<string, object> d = (IDictionary<string, object>)o;
            Lieu l = new Lieu();
            l.Nom = Texte(d, "name"); l.Region = Texte(d, "admin1"); l.Pays = Texte(d, "country");
            l.Lat = Nombre(d["latitude"]); l.Lon = Nombre(d["longitude"]);
            if (l.Nom.Length > 0) lieux.Add(l);
        }
        return lieux;
    }
}

// ---------- Minuteur pomodoro : 25 min de travail, 5 min de pause, 15 min de pause longue toutes les 4 séances ----------
enum PhaseMin { Arret, Travail, Pause, PauseLongue }

class Minuteur
{
    public const int Travail = 25, Courte = 5, Longue = 15;
    public PhaseMin Phase = PhaseMin.Arret;
    public bool EnCours;       // le compte à rebours avance
    public int Cycle = 1;      // numéro de la séance de travail, de 1 à 4
    DateTime fin;
    TimeSpan reste = TimeSpan.Zero;

    public bool Actif { get { return Phase != PhaseMin.Arret; } }

    public TimeSpan Restant
    {
        get
        {
            if (!EnCours) return reste;
            TimeSpan t = fin - DateTime.Now;
            return t < TimeSpan.Zero ? TimeSpan.Zero : t;
        }
    }

    public TimeSpan DureePhase
    {
        get { return TimeSpan.FromMinutes(Phase == PhaseMin.Travail ? Travail : Phase == PhaseMin.Pause ? Courte : Longue); }
    }

    // Arrêté : lance la séance 1. En pause : reprend là où il s'était arrêté.
    public void Demarrer()
    {
        if (Phase == PhaseMin.Arret) { Phase = PhaseMin.Travail; Cycle = 1; reste = DureePhase; }
        fin = DateTime.Now + reste;
        EnCours = true;
    }

    public void Pause()
    {
        if (!EnCours) return;
        reste = Restant;
        EnCours = false;
    }

    public void Raz() { Phase = PhaseMin.Arret; EnCours = false; Cycle = 1; reste = TimeSpan.Zero; }

    public void Passer() { if (Actif) Suivante(); }

    void Suivante()
    {
        if (Phase == PhaseMin.Travail) Phase = Cycle >= 4 ? PhaseMin.PauseLongue : PhaseMin.Pause;
        else
        {
            Cycle = Phase == PhaseMin.PauseLongue ? 1 : Cycle + 1;
            Phase = PhaseMin.Travail;
        }
        reste = DureePhase;
        fin = DateTime.Now + reste;
        EnCours = true;
    }

    // Appelée chaque seconde. Renvoie la phase qui commence quand la précédente vient de finir, sinon Arret.
    public PhaseMin Tic()
    {
        if (!EnCours || DateTime.Now < fin) return PhaseMin.Arret;
        Suivante();
        return Phase;
    }
}

// ---------- Le widget ----------
enum Module { Musique = 0, Agenda = 1, Tibias = 2, Meteo = 3, Minuteur = 4, Notes = 5 }

// ---------- Carnet : un seul fichier texte dans %APPDATA%\WidgetBureau ----------
static class Carnet
{
    public static readonly string Fichier = Path.Combine(Dossiers.Bureau, "notes.txt");

    // Renvoie null si le fichier existe mais ne se lit pas : on ne doit jamais l'écraser dans ce cas.
    public static string Lire()
    {
        try { return File.Exists(Fichier) ? File.ReadAllText(Fichier, Encoding.UTF8) : ""; }
        catch { return null; }
    }

    // Écriture en deux temps : un plantage au milieu ne laisse pas un carnet tronqué.
    public static void Ecrire(string texte)
    {
        Directory.CreateDirectory(Dossiers.Bureau);
        string temporaire = Fichier + ".tmp";
        File.WriteAllText(temporaire, texte, new UTF8Encoding(false));
        if (File.Exists(Fichier)) File.Replace(temporaire, Fichier, null);
        else File.Move(temporaire, Fichier);
    }
}

// Fenêtre qui porte la zone de saisie : la fenêtre du widget est dessinée pixel par pixel et ne peut pas contenir de contrôle.
class FenetreCarnet : Form
{
    public readonly TextBox Saisie = new TextBox();

    public FenetreCarnet()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Padding = new Padding(1);
        Saisie.Multiline = true;
        Saisie.AcceptsReturn = true;
        Saisie.AcceptsTab = false;
        Saisie.WordWrap = true;
        Saisie.ScrollBars = ScrollBars.Vertical;
        Saisie.BorderStyle = BorderStyle.None;
        Saisie.Font = new Font("Segoe UI", 9f);
        Saisie.Dock = DockStyle.Fill;
        Controls.Add(Saisie);
    }

    // L'ouverture au survol ne doit pas voler le clavier ; le premier clic dans la zone, lui, l'active.
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW : ni barre des tâches ni Alt+Tab
            return cp;
        }
    }
}
enum Expression { Repos, Musique, Dort, Alerte, Parle }

// Ce que dit le tamia : une file de courts messages, un seul affiché à la fois.
class Parole
{
    public class Message { public string Texte = ""; public DateTime Fin; public int Duree; }

    readonly Queue<Message> file = new Queue<Message>();
    readonly Dictionary<string, bool> dites = new Dictionary<string, bool>();
    public Message Courant;

    // Une clé déjà dite n'est pas répétée. Renvoie vrai si le message est pris en compte.
    public bool Dire(string cle, string texte, int millisecondes)
    {
        if (cle != null)
        {
            if (dites.ContainsKey(cle)) return false;
            dites[cle] = true;
        }
        Message m = new Message();
        m.Texte = texte; m.Duree = millisecondes;
        if (Courant == null) Demarrer(m);
        else if (file.Count < 3) file.Enqueue(m);
        return true;
    }

    // Réponse à un clic : passe devant tout le reste.
    public void Forcer(string texte, int millisecondes)
    {
        file.Clear();
        Message m = new Message();
        m.Texte = texte; m.Duree = millisecondes;
        Demarrer(m);
    }

    void Demarrer(Message m) { Courant = m; m.Fin = DateTime.Now.AddMilliseconds(m.Duree); }

    public void Taire() { file.Clear(); Courant = null; }

    // Renvoie vrai quand ce qui s'affiche a changé.
    public bool Tic(bool retenir)
    {
        if (Courant == null || retenir || DateTime.Now < Courant.Fin) return false;
        Courant = null;
        if (file.Count > 0) Demarrer(file.Dequeue());
        return true;
    }
}

class Zone
{
    public Rectangle R;
    public string Id, Bulle;
    public Action Clic;
}

class BoutonDef
{
    public string Texte, Id, Bulle;
    public int Style; // 0 principal, 1 normal, 2 discret
    public Action Clic;
}

// Fenêtre sans bordure, au premier plan, avec ombre portée. Elle ne prend jamais le focus du clavier :
// ni quand elle se déplie ou affiche une alerte, ni quand on clique sur ses boutons.
class Widget : Form
{
    const int Largeur = 340, BulleReduite = 240, HauteurTete = 56, MaxParJour = 5;
    const TextFormatFlags Ligne = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
    const TextFormatFlags LigneEllipse = Ligne | TextFormatFlags.EndEllipsis;
    const TextFormatFlags Centre = Ligne | TextFormatFlags.HorizontalCenter;
    const TextFormatFlags Bloc = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
    static readonly float[] BarresEteintes = { 0.22f, 0.22f, 0.22f, 0.22f };
    static readonly float[] BarresPause = { 0.34f, 0.52f, 0.27f, 0.43f };
    static readonly float[] BarresFigees = { 0.55f, 0.9f, 0.4f, 0.7f };

    public event Action<Commande> CommandeMusique;
    public event Action<DateTime> OuvrirJour;
    public event Action AjouterAgenda, OuvrirReglagesTibias, ChoisirVille;

    readonly float k;
    readonly Reglages reglages;
    readonly EtatMusique musique;
    readonly EtatAgenda agenda;
    readonly Tibias tibias;
    readonly EtatMeteo meteo;
    readonly Minuteur minuteur;
    public readonly Parole parole = new Parole();
    readonly Font fTitre = new Font("Segoe UI Semibold", 10.5f);
    readonly Font fTexte = new Font("Segoe UI", 9f);
    readonly Font fGras = new Font("Segoe UI Semibold", 9f);
    readonly Font fPetit = new Font("Segoe UI", 8f);
    readonly Font fGrand = new Font("Segoe UI Semibold", 14f);
    readonly Font fMinuteur = new Font("Segoe UI Semibold", 26f);
    readonly Font fTuile = new Font("Segoe UI Semibold", 8.5f);
    readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer survolTimer = new System.Windows.Forms.Timer();
    readonly Stopwatch horloge = Stopwatch.StartNew();
    readonly float[] barres = { 0.22f, 0.22f, 0.22f, 0.22f };
    readonly ToolTip bulle = new ToolTip();
    readonly Graphics mes; // sert seulement à mesurer le texte, à la même résolution que l'écran

    List<Zone> zones = new List<Zone>(), zonesEnCours;
    Palette couleurs = Palette.Sombre;
    Color accent = ColorTranslator.FromHtml("#0078D4"), tuileMusique = Color.Gray;
    bool deplie, animations = true, glisse, choixPause, rendu;
    DateTime parleJusqua = DateTime.MinValue;
    int joursAffiches = 4, parJour = MaxParJour;
    string zoneSurvolee, zonePressee, texteBulle;
    DateTime debutSurvol = DateTime.MinValue, finSurvol = DateTime.MinValue;
    Point? departGlisser;
    Point origine = Point.Empty; // décalage des zones de clic quand on dessine le corps de la bulle à part
    FenetreCarnet carnet;                       // zone de saisie du bloc-notes, posée par-dessus la bulle
    Rectangle zoneNotes = Rectangle.Empty;      // emplacement du bloc-notes dans la fenêtre, mis à jour à chaque rendu
    string notesEnregistrees = "", erreurNotes; // dernier texte écrit sur disque ; dernière erreur d'écriture
    bool notesIllisibles;
    readonly System.Windows.Forms.Timer sauvegardeNotes = new System.Windows.Forms.Timer();

    public bool MenuOuvert;
    public Module? ModuleTemporaire; // l'alerte tibias affiche son module sans changer ton choix

    public Widget(float echelle, Reglages r, EtatMusique m, EtatAgenda a, Tibias t, EtatMeteo me, Minuteur mn)
    {
        k = echelle; reglages = r; musique = m; agenda = a; tibias = t; meteo = me; minuteur = mn;
        Bitmap mb = new Bitmap(1, 1);
        mb.SetResolution(96f * k, 96f * k);
        mes = Graphics.FromImage(mb);
        mes.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MaximizeBox = false;
        Text = "Widget";
        tuileMusique = couleurs.Eteint;
        anim.Interval = 60;
        anim.Tick += delegate { Animer(); };
        survolTimer.Interval = 80;
        survolTimer.Tick += delegate { Survol(); };
        survolTimer.Start();
        sauvegardeNotes.Interval = 4000;
        sauvegardeNotes.Tick += delegate { sauvegardeNotes.Stop(); EnregistrerNotes(); };
    }

    int Px(double v) { return (int)Math.Round(v * k); }
    public bool Muet { get { return reglages.Oui("Buddy.Muet", false); } }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000008 | 0x00000080 | 0x00080000; // WS_EX_TOPMOST, WS_EX_TOOLWINDOW, WS_EX_LAYERED
            return cp;
        }
    }

    // Fenêtre à transparence par pixel : tout se dessine dans Rendre(), jamais par WM_PAINT.
    protected override void OnPaint(PaintEventArgs e) { }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    public new void Invalidate() { Rendre(); }
    public new void Invalidate(Rectangle r) { Rendre(); }

    protected override void WndProc(ref Message m)
    {
        // Un clic gauche ne rend pas la fenêtre active : le focus reste là où tu tapais.
        if (m.Msg == 0x0021 && ((m.LParam.ToInt64() >> 16) & 0xFFFF) == 0x0201) // WM_MOUSEACTIVATE + WM_LBUTTONDOWN
        {
            m.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        if (m.Msg == 0x0312) // WM_HOTKEY : F1 à F6 sautent directement à une page du carrousel
        {
            int i = m.WParam.ToInt32() - 1;
            List<Module> l = Pages();
            if (deplie && !tibias.EnAttente && parole.Courant == null && i >= 0 && i < l.Count)
            {
                Page = l[i];
                choixPause = false;
                Rafraichir();
            }
            return;
        }
        base.WndProc(ref m);
    }

    // F1 à F6 ne sont captées que pendant que le widget est déplié ; au repli, les autres applications les retrouvent.
    bool raccourcisActifs;
    void ReglerRaccourcis(bool actifs)
    {
        if (actifs == raccourcisActifs || !IsHandleCreated) return;
        raccourcisActifs = actifs;
        for (int i = 0; i < 6; i++)
        {
            if (actifs) Natif.RegisterHotKey(Handle, i + 1, 0, (uint)(0x70 + i)); // un échec (touche déjà prise) est ignoré
            else Natif.UnregisterHotKey(Handle, i + 1);
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ReglerRaccourcis(false);
        base.OnHandleDestroyed(e);
    }

    // ---------- État ----------
    // Le module de base est Spotify (ou l'agenda si tu le choisis) ; les tibias ne s'affichent que de passage :
    // à l'heure d'un exercice, ou quand tu ouvres leur onglet, jusqu'à ce que le widget se replie.
    // Module par défaut (réglage « Module ») : toujours visible dans l'en-tête du tamia, musique ou agenda.
    public Module Defaut { get { return reglages.Texte("Module.Defaut", "musique") == "agenda" ? Module.Agenda : Module.Musique; } }
    public Module Page; // page du carrousel montrée dans la bulle dépliée

    // L'en-tête du tamia montre le module par défaut ; un exercice en attente n'y change que son humeur.
    Module ModulePilule { get { return Defaut; } }

    Expression HumeurTamia
    {
        get
        {
            if (tibias.EnAttente) return Expression.Alerte;
            if (parole.Courant != null || DateTime.Now < parleJusqua) return Expression.Parle;
            if (musique.EnLecture) return Expression.Musique;
            return Expression.Dort;
        }
    }

    public bool Animations
    {
        get { return animations; }
        set { if (animations != value) { animations = value; Rafraichir(); } }
    }

    public bool AppliquerTheme(Palette p, Color nouvelAccent)
    {
        if (p == couleurs && nouvelAccent.ToArgb() == accent.ToArgb()) return false;
        couleurs = p;
        accent = nouvelAccent;
        return true;
    }

    public void Rafraichir()
    {
        if (glisse) return;
        Placer();
        if (!anim.Enabled && Visible) anim.Start();
        Invalidate();
    }

    public void Resume(out string principal, out string secondaire)
    {
        Color c;
        ResumePilule(ModulePilule, out principal, out secondaire, out c);
    }

    // ---------- Position ----------
    // La pilule est calée dans un coin (ou là où tu l'as glissée) ; dépliée, la fenêtre grandit
    // vers l'intérieur de l'écran à partir de la pilule.
    // Bande de la barre des tâches de l'écran principal (en bas ou en haut), si elle est visible.
    Rectangle? BandeBarre()
    {
        Screen sc = Screen.PrimaryScreen;
        Rectangle b = sc.Bounds, w = sc.WorkingArea;
        if (w.Bottom < b.Bottom) return new Rectangle(b.Left, w.Bottom, b.Width, b.Bottom - w.Bottom);
        if (w.Top > b.Top) return new Rectangle(b.Left, b.Top, b.Width, w.Top - b.Top);
        return null; // barre masquée ou sur le côté
    }

    bool EnBarre { get { return reglages.Oui("Barre", false) && BandeBarre().HasValue; } }

    // Le buddy est un carré : 56 px, ou la hauteur de la barre des tâches moins une marge.
    int TailleBuddy { get { return EnBarre ? Math.Max(Px(30), Math.Min(Px(HauteurTete), BandeBarre().Value.Height - Px(8))) : Px(HauteurTete); } }

    // Tout ce qui se voit, en coordonnées de la fenêtre (sauf Fenetre : coordonnées d'écran).
    class Dispo
    {
        public Rectangle Fenetre, Buddy, Bulle, Rangee, Corps;
        public bool Gauche, Bas; // bulle à gauche du buddy ; bulle qui s'ouvre vers le haut
    }
    Dispo d;
    int ticsHaut;

    // La bulle s'élargit pour un titre long, le temps du morceau (recalculée seulement quand le morceau change).
    public double? TempsForce; // --capture : fige l'horloge
    double Temps { get { return TempsForce.HasValue ? TempsForce.Value : horloge.Elapsed.TotalSeconds; } }

    // Rythme du headbang : propre à chaque morceau (le tempo réel de Spotify n'est pas accessible).
    string cleRythme;
    double hzCache = 2.0;
    double Rythme()
    {
        string cle = musique.Artiste + "|" + musique.Titre;
        if (cle != cleRythme)
        {
            cleRythme = cle;
            uint h = 2166136261;
            foreach (char ch in cle) { h ^= ch; h *= 16777619; }
            hzCache = (90 + h % 61) / 60.0; // 90 à 150 battements par minute
        }
        return hzCache;
    }

    string cleLargeur;
    int largeurCache;
    int LargeurReduite()
    {
        string principal, secondaire;
        Color c;
        ResumePilule(ModulePilule, out principal, out secondaire, out c);
        bool uneLigne = TailleBuddy < Px(48);
        string cle = principal + "|" + secondaire + "|" + uneLigne + "|" + minuteur.Actif;
        if (cle != cleLargeur)
        {
            cleLargeur = cle;
            int w = uneLigne ? Mesure(principal, fGras) + Px(6) + Mesure(secondaire, fTexte) : Math.Max(Mesure(principal, fTitre), Mesure(secondaire, fTexte));
            if (minuteur.Actif) w += Mesure("00:00", fGras) + Px(32);
            int maxi = Math.Max(Px(BulleReduite), Screen.PrimaryScreen.Bounds.Width / 3);
            largeurCache = Math.Max(Px(BulleReduite), Math.Min(w + Px(30), maxi));
        }
        return largeurCache;
    }

    bool Large { get { return deplie || parole.Courant != null || tibias.EnAttente; } }

    // La fenêtre est la boîte englobante du buddy et de sa bulle ; le buddy garde sa place quand la bulle grandit.
    void Placer()
    {
        int S = TailleBuddy, gap = Px(8), m = Px(6);
        bool large = Large;
        int wr = LargeurReduite();
        int wb = large ? Math.Max(Px(Largeur), wr) : wr;
        int corps = large ? Corps(null, Px(6)) : 0;
        if (corps <= Px(6)) corps = 0;
        int hb = S + (corps > 0 ? corps + Px(2) : 0);
        int W = 2 * m + S + gap + wb, H = 2 * m + hb;

        Point b;
        bool gauche, bas;
        Rectangle zone;
        if (EnBarre)
        {
            Rectangle bande = BandeBarre().Value, ecran = Screen.PrimaryScreen.Bounds;
            zone = ecran;
            int bx = reglages.Entier("X", bande.Left + Px(120));
            gauche = bx + S / 2 > ecran.Left + ecran.Width / 2;
            bas = bande.Top > ecran.Top;
            int mini = gauche ? bande.Left + wb + gap + m : bande.Left + m;
            int maxi = gauche ? bande.Right - S - m : bande.Right - S - gap - wb - m;
            b = new Point(Math.Max(mini, Math.Min(bx, maxi)), bande.Top + (bande.Height - S) / 2);
        }
        else
        {
            string coin = reglages.Texte("Coin", "BasDroite");
            zone = Screen.PrimaryScreen.WorkingArea;
            Rectangle rp = Rectangle.Empty;
            if (coin == "Libre")
            {
                rp = new Rectangle(reglages.Entier("X", 0), reglages.Entier("Y", 0), S, S);
                Screen ecran = null;
                foreach (Screen sc in Screen.AllScreens) if (sc.WorkingArea.IntersectsWith(rp)) ecran = sc;
                if (ecran != null) zone = ecran.WorkingArea; else coin = "BasDroite"; // écran débranché depuis
            }
            if (coin != "Libre")
            {
                int marge = Px(12);
                rp = new Rectangle(coin.EndsWith("Gauche") ? zone.Left + marge : zone.Right - S - marge,
                    coin.StartsWith("Haut") ? zone.Top + marge : zone.Bottom - S - marge, S, S);
            }
            gauche = rp.X + S / 2 > zone.X + zone.Width / 2;
            bas = rp.Y + S / 2 > zone.Y + zone.Height / 2;
            b = rp.Location;
        }

        Dispo nd = new Dispo();
        nd.Gauche = gauche; nd.Bas = bas;
        nd.Bulle = new Rectangle(gauche ? m : m + S + gap, m, wb, hb);
        nd.Buddy = new Rectangle(gauche ? m + wb + gap : m, bas ? H - m - S : m, S, S);
        nd.Rangee = new Rectangle(nd.Bulle.X, bas ? nd.Bulle.Bottom - S : nd.Bulle.Y, wb, S);
        nd.Corps = corps > 0 ? new Rectangle(nd.Bulle.X, bas ? nd.Bulle.Y : nd.Bulle.Y + S + Px(2), Px(Largeur), corps) : Rectangle.Empty;
        Rectangle fen = new Rectangle(b.X - nd.Buddy.X, b.Y - nd.Buddy.Y, W, H);
        fen.X = Math.Max(zone.Left, Math.Min(fen.X, zone.Right - W));
        fen.Y = Math.Max(zone.Top, Math.Min(fen.Y, zone.Bottom - H));
        nd.Fenetre = fen;
        d = nd;
        if (Bounds != fen) Bounds = fen;
    }

    // Sous la ligne titre/artiste : l'exercice, le message du tamia, ou le résumé du survol.
    int Corps(Graphics g, int y)
    {
        if (tibias.EnAttente) return ModuleTibias(g, y);
        if (parole.Courant != null) return Bulle(g, y, parole.Courant.Texte);
        if (deplie) return Carrousel(g, y);
        return y;
    }

    // Le message du tamia, en texte dans la bulle large.
    int Bulle(Graphics g, int y, string texte)
    {
        int x = Px(16), w = Px(Largeur) - Px(32);
        int h = Paragraphe(g, texte, fTexte, x, y, w, couleurs.Texte);
        return y + h + Px(8);
    }

    // ---------- Carrousel : une page à la fois dans la bulle dépliée ----------
    List<Module> Pages()
    {
        List<Module> l = new List<Module> { Module.Musique, Module.Agenda, Module.Meteo, Module.Minuteur, Module.Notes };
        if (tibias.ExercicesActifs) l.Add(Module.Tibias);
        return l;
    }

    static string NomModule(Module m)
    {
        return m == Module.Musique ? Lang.T("Musique", "Music", "Música") : m == Module.Agenda ? Lang.T("Agenda", "Calendar", "Agenda")
            : m == Module.Meteo ? Lang.T("Météo", "Weather", "Tiempo") : m == Module.Minuteur ? "Pomodoro" : m == Module.Notes ? Lang.T("Notes", "Notes", "Notas") : "Tibias";
    }

    void AllerA(int pas)
    {
        List<Module> l = Pages();
        int i = l.IndexOf(Page);
        if (i < 0) i = 0;
        Page = l[(i + pas + l.Count) % l.Count];
        choixPause = false;
        Rafraichir();
    }

    // Le contenu de la page courante, sans la barre de navigation.
    int ContenuPage(Graphics g, int y)
    {
        switch (Page)
        {
            case Module.Agenda:
                parJour = 3; // on limite les lignes par jour pour garder la bulle courte
                y = ModuleAgenda(g, y);
                parJour = MaxParJour;
                return y;
            case Module.Meteo:
                return ModuleMeteo(g, y);
            case Module.Minuteur:
                return ModuleMinuteur(g, y);
            case Module.Notes:
                return ModuleNotes(g, y);
            case Module.Tibias:
                return ModuleTibias(g, y);
            default:
                if (Defaut != Module.Musique) // l'en-tête montre l'agenda : le morceau en cours est ici
                {
                    string p, s;
                    Color c;
                    ResumePilule(Module.Musique, out p, out s, out c);
                    if (g != null)
                    {
                        Txt(g, p, fTitre, new Rectangle(Px(16), y, Px(Largeur) - Px(32), Px(22)), c, LigneEllipse);
                        Txt(g, s, fTexte, new Rectangle(Px(16), y + Px(22), Px(Largeur) - Px(32), Px(18)), couleurs.Discret, LigneEllipse);
                    }
                    y += Px(46);
                }
                return Controles(g, y);
        }
    }

    // La barre de navigation reste collée à l'en-tête du tamia : elle ne bouge pas quand la hauteur de la page change.
    int Carrousel(Graphics g, int y)
    {
        List<Module> l = Pages();
        if (!l.Contains(Page)) Page = Defaut;
        if (l.Count < 2) return ContenuPage(g, y);
        int hn = Px(38), h = ContenuPage(null, 0);
        if (g == null) return y + h + hn;
        bool bas = d != null && d.Bas;
        ContenuPage(g, bas ? y : y + hn);
        Navigation(g, bas ? y + h : y, hn, l);
        return y + h + hn;
    }

    void Navigation(Graphics g, int y, int hn, List<Module> l)
    {
        int x0 = Px(10), w = Px(Largeur) - Px(20), bt = Px(34);
        Chevron(g, new Rectangle(x0, y, bt, hn), -1, "c-prec");
        Chevron(g, new Rectangle(x0 + w - bt, y, bt, hn), 1, "c-suiv");
        Txt(g, NomModule(Page), fGras, new Rectangle(x0 + bt, y + Px(1), w - 2 * bt, Px(18)), couleurs.Texte, Centre);
        int ic = Px(14), ecart = Px(10), total = l.Count * ic + (l.Count - 1) * ecart, sx = Px(Largeur) / 2 - total / 2;
        for (int i = 0; i < l.Count; i++)
        {
            Module m = l[i];
            string id = "c-p" + i;
            Rectangle r = new Rectangle(sx + i * (ic + ecart), y + Px(20), ic, ic);
            Rectangle zone = new Rectangle(r.X - Px(4), y + Px(18), ic + Px(8), ic + Px(4));
            if (zoneSurvolee == id) Dessin.Remplir(g, zone, Px(5), couleurs.Surligne);
            PictoModule(g, m, r, m == Page ? couleurs.Texte : couleurs.Discret);
            AjouterZone(zone, id, () => { Page = m; choixPause = false; Rafraichir(); }, NomModule(m) + " (F" + (i + 1) + ")");
        }
    }

    // Petits pictos au trait, de la même famille que les chevrons : un par module du carrousel.
    void PictoModule(Graphics g, Module m, Rectangle r, Color c)
    {
        float x = r.X, y = r.Y, s = r.Width, e = Math.Max(1.2f, Px(1.3));
        SmoothingMode ancien = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen p = new Pen(c, e))
        using (SolidBrush b = new SolidBrush(c))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            switch (m)
            {
                case Module.Musique: // croche
                    g.FillEllipse(b, x + s * 0.12f, y + s * 0.66f, s * 0.36f, s * 0.28f);
                    g.DrawLine(p, x + s * 0.45f, y + s * 0.78f, x + s * 0.45f, y + s * 0.1f);
                    g.DrawLine(p, x + s * 0.45f, y + s * 0.1f, x + s * 0.85f, y + s * 0.3f);
                    break;
                case Module.Agenda: // calendrier
                    g.DrawRectangle(p, x + s * 0.08f, y + s * 0.18f, s * 0.84f, s * 0.74f);
                    g.DrawLine(p, x + s * 0.08f, y + s * 0.42f, x + s * 0.92f, y + s * 0.42f);
                    g.DrawLine(p, x + s * 0.3f, y + s * 0.05f, x + s * 0.3f, y + s * 0.28f);
                    g.DrawLine(p, x + s * 0.7f, y + s * 0.05f, x + s * 0.7f, y + s * 0.28f);
                    break;
                case Module.Meteo: // soleil
                    g.DrawEllipse(p, x + s * 0.28f, y + s * 0.28f, s * 0.44f, s * 0.44f);
                    for (int a = 0; a < 8; a++)
                    {
                        double t = a * Math.PI / 4;
                        float cx = x + s / 2, cy = y + s / 2;
                        g.DrawLine(p, cx + (float)Math.Cos(t) * s * 0.34f, cy + (float)Math.Sin(t) * s * 0.34f, cx + (float)Math.Cos(t) * s * 0.48f, cy + (float)Math.Sin(t) * s * 0.48f);
                    }
                    break;
                case Module.Minuteur: // minuteur : cadran, aiguille, bouton
                    g.DrawEllipse(p, x + s * 0.12f, y + s * 0.22f, s * 0.76f, s * 0.76f);
                    g.DrawLine(p, x + s / 2, y + s * 0.6f, x + s / 2, y + s * 0.38f);
                    g.DrawLine(p, x + s * 0.4f, y + s * 0.08f, x + s * 0.6f, y + s * 0.08f);
                    break;
                case Module.Notes: // feuille et lignes
                    g.DrawRectangle(p, x + s * 0.18f, y + s * 0.06f, s * 0.64f, s * 0.88f);
                    g.DrawLine(p, x + s * 0.32f, y + s * 0.32f, x + s * 0.68f, y + s * 0.32f);
                    g.DrawLine(p, x + s * 0.32f, y + s * 0.5f, x + s * 0.68f, y + s * 0.5f);
                    g.DrawLine(p, x + s * 0.32f, y + s * 0.68f, x + s * 0.55f, y + s * 0.68f);
                    break;
                default: // tibias : un os en diagonale
                    g.DrawLine(p, x + s * 0.28f, y + s * 0.72f, x + s * 0.72f, y + s * 0.28f);
                    g.FillEllipse(b, x + s * 0.06f, y + s * 0.62f, s * 0.24f, s * 0.24f);
                    g.FillEllipse(b, x + s * 0.22f, y + s * 0.78f, s * 0.2f, s * 0.2f);
                    g.FillEllipse(b, x + s * 0.7f, y + s * 0.14f, s * 0.24f, s * 0.24f);
                    g.FillEllipse(b, x + s * 0.58f, y + s * 0.02f, s * 0.2f, s * 0.2f);
                    break;
            }
        }
        g.SmoothingMode = ancien;
    }

    void Chevron(Graphics g, Rectangle r, int sens, string id)
    {
        bool survol = zoneSurvolee == id;
        if (survol) Dessin.Remplir(g, r, Px(6), couleurs.Surligne);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, t = Px(4.5);
        using (Pen p = new Pen(survol ? couleurs.Texte : couleurs.Discret, Math.Max(1.5f, Px(1.6))))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            g.DrawLines(p, new PointF[] { new PointF(cx - sens * t / 2, cy - t), new PointF(cx + sens * t / 2, cy), new PointF(cx - sens * t / 2, cy + t) });
        }
        AjouterZone(r, id, () => AllerA(sens), sens < 0 ? Lang.T("Module précédent", "Previous module", "Módulo anterior") : Lang.T("Module suivant", "Next module", "Módulo siguiente"));
    }

    // La molette passe d'une page à l'autre quand la bulle est dépliée.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (deplie && !tibias.EnAttente && parole.Courant == null && Pages().Count > 1) AllerA(e.Delta < 0 ? 1 : -1);
    }

    // Phrase dite quand on clique sur le tamia : tout ce qu'il sait.
    public string Recit()
    {
        List<string> lignes = new List<string>();
        if (!musique.Ouvert) lignes.Add(Lang.T("Spotify n'est pas lancé.", "Spotify is not running.", "Spotify no está abierto."));
        else if (musique.Titre.Length == 0) lignes.Add(Lang.T("Rien en lecture sur Spotify.", "Nothing playing on Spotify.", "No suena nada en Spotify."));
        else lignes.Add((musique.EnLecture ? Lang.T("Tu écoutes ", "You are listening to ", "Estás escuchando ") : Lang.T("En pause : ", "Paused: ", "En pausa: "))
            + musique.Titre + (musique.Artiste.Length > 0 ? Lang.T(", de ", " by ", ", de ") + musique.Artiste : "") + ".");
        if (agenda.Agendas.Count > 0 && !agenda.RienDeLu)
        {
            string p, s;
            agenda.Resume(out p, out s);
            lignes.Add(Lang.T("Agenda : ", "Calendar: ", "Agenda: ") + p + (s.Length > 0 ? " — " + s : "") + ".");
        }
        string l1, l2;
        tibias.Statut(out l1, out l2);
        lignes.Add("Tibias : " + char.ToLower(l1[0]) + l1.Substring(1) + ".");
        return string.Join("\n", lignes.ToArray());
    }

    // Demande explicite (clic, menu) : le tamia répond même quand ses annonces sont coupées.
    public void Reciter() { parole.Forcer(Recit(), 12000); Rafraichir(); }

    string dernierMorceau;

    // Appelée chaque seconde : le tamia annonce un nouveau morceau et les événements qui approchent.
    public void Annonces()
    {
        if (Muet) return;
        bool dit = false;
        if (musique.EnLecture && musique.Titre.Length > 0)
        {
            string cle = musique.Artiste + "|" + musique.Titre;
            if (cle != dernierMorceau)
            {
                dernierMorceau = cle;
                parleJusqua = DateTime.Now.AddSeconds(3); // le tamia parle, sa bulle s'illumine ; le titre est déjà dans la bulle
                dit = true;
            }
        }
        if (!agenda.RienDeLu && agenda.Agendas.Count > 0)
        {
            DateTime maintenant = DateTime.Now;
            string aujourdhui = maintenant.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (reglages.Texte("Buddy.Resume", "") != aujourdhui)
            {
                reglages.Definir("Buddy.Resume", aujourdhui);
                List<Evenement> jour = agenda.EvenementsDu(maintenant.Date);
                string texte = jour.Count == 0 ? Lang.T("Rien de prévu aujourd'hui.", "Nothing planned today.", "Nada previsto hoy.")
                    : Lang.T("Aujourd'hui : ", "Today: ", "Hoy: ") + jour.Count + Lang.T(" événement", " event", " evento") + (jour.Count > 1 ? "s" : "")
                      + Lang.T(". Premier : ", ". First: ", ". Primero: ")
                      + (jour[0].Journee ? "" : jour[0].Debut.ToString("HH:mm") + " ") + jour[0].Titre + ".";
                dit |= parole.Dire(null, texte, 9000);
            }
            foreach (Evenement e in agenda.EvenementsDu(maintenant.Date))
            {
                if (e.Journee) continue;
                int minutes = (int)Math.Ceiling((e.Debut - maintenant).TotalMinutes);
                if (minutes < 1 || minutes > 10) continue;
                dit |= parole.Dire("ev|" + e.Debut.Ticks + "|" + e.Titre,
                    Lang.T("Dans ", "In ", "En ") + minutes + " min" + Lang.T(" : ", ": ", ": ") + e.Titre + (e.Lieu.Length > 0 ? " (" + e.Lieu + ")" : "") + ".", 12000);
            }
        }
        if (dit) Rafraichir();
    }

    // Pour --capture : état simulé sans toucher au clavier ni à la souris.
    public void Simuler(bool survol)
    {
        if (survol && !deplie) Page = Defaut;
        deplie = survol;
        tuileMusique = tibias.EnAttente ? Palette.TuileAmbre
            : musique.EnLecture ? musique.Teinte : musique.Ouvert ? Dessin.Desaturer(musique.Teinte, 0.65f) : couleurs.Eteint;
        Rafraichir();
    }

    // Image du widget (avec sa transparence) posée sur une couleur de fond, pour relire le rendu.
    public void Capturer(string fichier, Color fond)
    {
        IntPtr h = Handle;
        Placer();
        Bitmap final = Composer();
        using (Bitmap image = new Bitmap(final.Width, final.Height))
        {
            using (Graphics g = Graphics.FromImage(image)) { g.Clear(fond); g.DrawImageUnscaled(final, 0, 0); }
            image.Save(fichier, ImageFormat.Png);
            using (Bitmap zoom = new Bitmap(image.Width * 3, image.Height * 3))
            {
                using (Graphics gz = Graphics.FromImage(zoom)) { gz.InterpolationMode = InterpolationMode.NearestNeighbor; gz.PixelOffsetMode = PixelOffsetMode.Half; gz.DrawImage(image, 0, 0, zoom.Width, zoom.Height); }
                zoom.Save(fichier.Replace(".png", "-x3.png"), ImageFormat.Png);
            }
        }
    }

    // ---------- Survol : se déplie après un court instant, se replie quand la souris s'en va ----------
    void Survol()
    {
        if (!Visible || glisse) return;
        bool parle = parole.Tic(MenuOuvert);
        // La barre des tâches se remet au premier plan quand on clique dessus : le tamia y revient.
        if (EnBarre && ++ticsHaut % 6 == 0) Natif.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        DateTime maintenant = DateTime.Now;
        bool dedans = SurFormes() || MenuOuvert || zonePressee != null;
        bool voulu = deplie;
        if (dedans)
        {
            finSurvol = DateTime.MinValue;
            if (!deplie)
            {
                if (debutSurvol == DateTime.MinValue) debutSurvol = maintenant;
                else if ((maintenant - debutSurvol).TotalMilliseconds >= 150) voulu = true;
            }
        }
        else
        {
            debutSurvol = DateTime.MinValue;
            if (deplie && !tibias.ForceDeplie)
            {
                if (finSurvol == DateTime.MinValue) finSurvol = maintenant;
                else if ((maintenant - finSurvol).TotalMilliseconds >= 450) voulu = false;
            }
        }
        if (tibias.ForceDeplie) voulu = true;
        if (voulu == deplie) { if (parle) Rafraichir(); return; }
        deplie = voulu;
        ReglerRaccourcis(deplie);
        if (deplie) Page = Defaut; // chaque dépliage repart du module par défaut
        if (!deplie)
        {
            zoneSurvolee = null;
            choixPause = false;
            if (ModuleTemporaire == Module.Tibias && tibias.Vue == VueTibias.Repos) ModuleTemporaire = null;
        }
        Rafraichir();
    }

    // ---------- Animation : le tamia (clignement, dodelinement) et la couleur de son disque ----------
    bool SurFormes()
    {
        if (d == null || !IsHandleCreated) return false;
        Point p = PointToClient(Cursor.Position);
        return d.Buddy.Contains(p) || d.Bulle.Contains(p) || (carnet != null && carnet.Visible && carnet.Bounds.Contains(Cursor.Position));
    }

    void Animer()
    {
        Color cibleTuile = tibias.EnAttente ? Palette.TuileAmbre
            : musique.EnLecture ? musique.Teinte : musique.Ouvert ? Dessin.Desaturer(musique.Teinte, 0.65f) : couleurs.Eteint;
        if (!animations) tuileMusique = cibleTuile;
        else
        {
            tuileMusique = Dessin.Melanger(tuileMusique, cibleTuile, 0.15f);
            if (Dessin.Ecart(tuileMusique, cibleTuile) <= 2) tuileMusique = cibleTuile;
        }
        if (Visible) Rendre();
        if (!Visible) anim.Stop();
    }

    // ---------- Souris ----------
    Zone ZoneSous(Point p)
    {
        for (int i = zones.Count - 1; i >= 0; i--) if (zones[i].R.Contains(p)) return zones[i];
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && departGlisser.HasValue)
        {
            Point ici = Cursor.Position, depart = departGlisser.Value;
            if (Math.Abs(ici.X - depart.X) + Math.Abs(ici.Y - depart.Y) >= Px(5)) { Glisser(); return; }
        }
        Zone z = ZoneSous(e.Location);
        string id = zonePressee ?? (z == null ? null : z.Id);
        if (id == zoneSurvolee) return;
        zoneSurvolee = id;
        Cursor = z != null && z.Clic != null ? Cursors.Hand : Cursors.Default;
        string texte = z == null ? null : z.Bulle;
        if (texte != texteBulle) { texteBulle = texte; bulle.SetToolTip(this, texte); }
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Zone z = ZoneSous(e.Location);
            if (z != null && z.Clic != null) { zonePressee = z.Id; Invalidate(); return; }
            departGlisser = Cursor.Position;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        departGlisser = null;
        if (zonePressee != null)
        {
            string id = zonePressee;
            zonePressee = null;
            Zone z = ZoneSous(e.Location);
            if (e.Button == MouseButtons.Left && z != null && z.Id == id && z.Clic != null) z.Clic();
            Rafraichir();
            return;
        }
        base.OnMouseUp(e);
    }

    // Glisser le buddy n'importe où ; il retient sa nouvelle place (la barre des tâches l'accueille).
    void Glisser()
    {
        departGlisser = null;
        glisse = true;
        Natif.ReleaseCapture();
        Natif.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
        glisse = false;
        Rectangle? bande = BandeBarre();
        reglages.Definir("Barre", bande.HasValue && bande.Value.Contains(Cursor.Position));
        reglages.Definir("X", Left + d.Buddy.X);
        reglages.Definir("Y", Top + d.Buddy.Y);
        reglages.Definir("Coin", "Libre");
        Rafraichir();
    }

    // ---------- Petits outils de dessin ----------
    void AjouterZone(Rectangle r, string id, Action clic, string texteBulle)
    {
        if (zonesEnCours == null) return;
        Zone z = new Zone();
        z.R = r; z.R.Offset(origine); z.Id = id; z.Clic = clic; z.Bulle = texteBulle;
        zonesEnCours.Add(z);
    }

    // Mise en forme GDI+ équivalente aux drapeaux TextFormatFlags utilisés dans ce fichier.
    static StringFormat Format(TextFormatFlags f)
    {
        StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
        sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        if ((f & TextFormatFlags.WordBreak) == 0) sf.FormatFlags |= StringFormatFlags.NoWrap;
        sf.Trimming = (f & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter : StringTrimming.None;
        sf.Alignment = (f & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center : (f & TextFormatFlags.Right) != 0 ? StringAlignment.Far : StringAlignment.Near;
        sf.LineAlignment = (f & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center : StringAlignment.Near;
        sf.HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.None;
        return sf;
    }

    int Mesure(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        using (StringFormat sf = Format(Ligne)) return (int)Math.Ceiling(mes.MeasureString(s, f, 100000, sf).Width);
    }

    static void Txt(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags drapeaux)
    {
        if (string.IsNullOrEmpty(s)) return;
        using (SolidBrush b = new SolidBrush(c)) using (StringFormat sf = Format(drapeaux)) g.DrawString(s, f, b, r, sf);
    }

    // Texte sur une ligne qui s'estompe au lieu d'être coupé par « … ».
    void TexteFondu(Graphics g, string s, Font f, int x, int y, int fin, int h, Color c, Color fond)
    {
        if (string.IsNullOrEmpty(s) || fin <= x) return;
        int largeur = Mesure(s, f);
        Region avant = g.Clip;
        g.SetClip(new Rectangle(x, y, fin - x, h));
        Txt(g, s, f, new Rectangle(x, y, Math.Max(fin - x, largeur + 2), h), c, Ligne);
        g.Clip = avant;
        if (largeur <= fin - x) return;
        int l = Px(24);
        using (LinearGradientBrush degrade = new LinearGradientBrush(new Rectangle(fin - l - 1, y, l + 2, h), Color.FromArgb(0, fond), fond, LinearGradientMode.Horizontal))
            g.FillRectangle(degrade, new Rectangle(fin - l, y, l, h));
    }

    int Paragraphe(Graphics g, string s, Font f, int x, int y, int largeur, Color c)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int h;
        using (StringFormat sf = Format(Bloc)) h = (int)Math.Ceiling(mes.MeasureString(s, f, largeur, sf).Height);
        if (g != null) Txt(g, s, f, new Rectangle(x, y, largeur, h + 2), c, Bloc);
        return h;
    }

    static BoutonDef Def(string texte, int style, string id, Action clic, string texteBulle)
    {
        BoutonDef b = new BoutonDef();
        b.Texte = texte; b.Style = style; b.Id = id; b.Clic = clic; b.Bulle = texteBulle;
        return b;
    }

    // Une rangée de boutons, renvoyée à la ligne si besoin ; renvoie le bas de la rangée.
    int Boutons(Graphics g, int y, List<BoutonDef> liste)
    {
        int x0 = Px(16), xMax = Px(Largeur) - Px(16), x = x0, h = Px(28), ecart = Px(6);
        foreach (BoutonDef b in liste)
        {
            int w = Mesure(b.Texte, fGras) + Px(26);
            if (x > x0 && x + w > xMax) { x = x0; y += h + ecart; }
            if (g != null)
            {
                Rectangle r = new Rectangle(x, y, w, h);
                bool survol = zoneSurvolee == b.Id, presse = zonePressee == b.Id;
                Color fond, texte;
                if (b.Style == 0) { fond = survol ? Dessin.Melanger(accent, Color.White, 0.14f) : accent; texte = Dessin.Encre(accent); }
                else if (b.Style == 1) { fond = survol ? couleurs.Bordure : couleurs.Surligne; texte = couleurs.Texte; }
                else { fond = survol ? couleurs.Surligne : couleurs.Fond; texte = couleurs.Discret; }
                if (presse) fond = Dessin.Melanger(fond, couleurs.Fond, 0.3f);
                Dessin.Remplir(g, r, h / 2f, fond);
                Txt(g, b.Texte, fGras, r, texte, Centre);
                AjouterZone(r, b.Id, b.Clic, b.Bulle);
            }
            x += w + ecart;
        }
        return y + h;
    }

    // ---------- Dessin ----------
    Bitmap tCont, tMasque, tFinal, tCorps;
    int[] bufC, bufM;

    Bitmap Tampon(ref Bitmap b, int w, int h, PixelFormat f)
    {
        if (b == null || b.Width != w || b.Height != h) { if (b != null) b.Dispose(); b = new Bitmap(w, h, f); b.SetResolution(96f * k, 96f * k); }
        return b;
    }

    // Le contenu est dessiné sur un bitmap opaque (texte net) ; la forme (buddy, bulle, queue) est dessinée à part,
    // lissée, dans un masque dont le canal alpha devient la transparence de la fenêtre.
    Bitmap Composer()
    {
        Dispo dd = d;
        int W = dd.Fenetre.Width, H = dd.Fenetre.Height, n = W * H;
        zonesEnCours = new List<Zone>();
        Bitmap contenu = Tampon(ref tCont, W, H, PixelFormat.Format32bppRgb);
        Bitmap masque = Tampon(ref tMasque, W, H, PixelFormat.Format32bppArgb);
        zoneNotes = Rectangle.Empty;
        using (Graphics g = Graphics.FromImage(contenu)) Dessiner(g, dd);
        using (Graphics gm = Graphics.FromImage(masque))
        {
            gm.Clear(Color.Transparent);
            gm.SmoothingMode = SmoothingMode.AntiAlias;
            gm.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Formes(gm, dd, true);
        }
        zones = zonesEnCours;
        zonesEnCours = null;

        Bitmap final = Tampon(ref tFinal, W, H, PixelFormat.Format32bppArgb);
        Rectangle r = new Rectangle(0, 0, W, H);
        if (bufC == null || bufC.Length != n) { bufC = new int[n]; bufM = new int[n]; }
        BitmapData bc = contenu.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(bc.Scan0, bufC, 0, n);
        contenu.UnlockBits(bc);
        BitmapData bm = masque.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bm.Scan0, bufM, 0, n);
        masque.UnlockBits(bm);
        for (int i = 0; i < n; i++) bufC[i] = (int)(((uint)bufM[i] & 0xFF000000u) | ((uint)bufC[i] & 0x00FFFFFFu));
        BitmapData bf = final.LockBits(r, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bufC, 0, bf.Scan0, n);
        final.UnlockBits(bf);
        return final;
    }

    void Rendre()
    {
        if (rendu || d == null || !IsHandleCreated || !Visible) return;
        rendu = true;
        try
        {
            Bitmap image = Composer();
            IntPtr ecran = Natif.GetDC(IntPtr.Zero), memoire = Natif.CreateCompatibleDC(ecran), hbm = image.GetHbitmap(Color.FromArgb(0));
            IntPtr ancien = Natif.SelectObject(memoire, hbm);
            try
            {
                Natif.PointN dest = new Natif.PointN(), src = new Natif.PointN();
                dest.X = d.Fenetre.X; dest.Y = d.Fenetre.Y;
                Natif.TailleN taille = new Natif.TailleN();
                taille.W = image.Width; taille.H = image.Height;
                Natif.Melange melange = new Natif.Melange();
                melange.Op = 0; melange.Drapeaux = 0; melange.Alpha = 255; melange.Format = 1; // AC_SRC_OVER, AC_SRC_ALPHA
                Natif.UpdateLayeredWindow(Handle, ecran, ref dest, ref taille, memoire, ref src, 0, ref melange, 2); // ULW_ALPHA
            }
            finally
            {
                Natif.SelectObject(memoire, ancien);
                Natif.DeleteObject(hbm);
                Natif.DeleteDC(memoire);
                Natif.ReleaseDC(IntPtr.Zero, ecran);
            }
        }
        finally { rendu = false; }
        SynchroNotes();
    }

    // Formes pleines : bulle arrondie, queue vers le buddy, carré arrondi du buddy (masque seulement).
    void Formes(Graphics g, Dispo dd, bool masque)
    {
        Rectangle b = dd.Bulle;
        Color remplissage = masque ? Color.White : couleurs.Fond;
        bool illumine = DateTime.Now < parleJusqua;
        Color trait = illumine ? accent : couleurs.Bordure;
        int cy = dd.Rangee.Y + dd.Rangee.Height / 2, demi = Px(6);
        Point[] queue = dd.Gauche
            ? new Point[] { new Point(b.Right - 1, cy - demi), new Point(b.Right + Px(7), cy), new Point(b.Right - 1, cy + demi) }
            : new Point[] { new Point(b.X + 1, cy - demi), new Point(b.X - Px(7), cy), new Point(b.X + 1, cy + demi) };
        using (GraphicsPath p = Dessin.Arrondi(new RectangleF(b.X + 0.5f, b.Y + 0.5f, b.Width - 1, b.Height - 1), Px(12)))
        using (SolidBrush pinceau = new SolidBrush(remplissage))
        using (Pen stylo = new Pen(trait, illumine ? 2f : 1f))
        {
            g.FillPath(pinceau, p);
            if (!masque) g.DrawPath(stylo, p);
            g.FillPolygon(pinceau, queue);
            if (!masque)
            {
                float bx = dd.Gauche ? b.Right - 0.5f : b.X + 0.5f;
                g.DrawLine(stylo, bx, cy - demi, queue[1].X, queue[1].Y);
                g.DrawLine(stylo, queue[1].X, queue[1].Y, bx, cy + demi);
            }
        }
        if (masque)
            using (GraphicsPath t = Dessin.Silhouette(dd.Buddy))
            using (Matrix mv = Dessin.Mouvement(dd.Buddy, HumeurTamia, Temps, animations, Rythme()))
            using (SolidBrush blanc = new SolidBrush(Color.White))
            {
                g.Transform = mv;
                g.FillPath(blanc, t);
                g.ResetTransform();
            }
    }

    void Dessiner(Graphics g, Dispo dd)
    {
        g.Clear(couleurs.Fond);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Formes(g, dd, false);
        if (FondMeteo) Dessin.FondMeteo(g, dd.Bulle, dd.Rangee, meteo.Code, meteo.Jour, couleurs.Discret, k, LargeurBadgeMin());
        Dessin.Buddy(g, dd.Buddy, HumeurTamia, Temps, tuileMusique, animations, Rythme());
        Rangee(g, dd);
        if (dd.Corps.Height > 0)
        {
            Bitmap corps = Tampon(ref tCorps, dd.Corps.Width, dd.Corps.Height, PixelFormat.Format32bppRgb);
            using (Graphics gc = Graphics.FromImage(corps))
            {
                gc.Clear(couleurs.Fond);
                gc.SmoothingMode = SmoothingMode.AntiAlias;
                gc.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gc.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                if (FondMeteo)
                {
                    gc.TranslateTransform(-dd.Corps.X, -dd.Corps.Y); // le fond continue d'un bitmap à l'autre
                    Dessin.FondMeteo(gc, dd.Bulle, dd.Rangee, meteo.Code, meteo.Jour, couleurs.Discret, k, LargeurBadgeMin());
                    gc.ResetTransform();
                }
                origine = dd.Corps.Location;
                Corps(gc, Px(6));
                origine = Point.Empty;
            }
            g.DrawImageUnscaled(corps, dd.Corps.Location);
        }
    }

    void ResumePilule(Module m, out string principal, out string secondaire, out Color couleurPrincipale)
    {
        couleurPrincipale = couleurs.Texte;
        switch (m)
        {
            case Module.Musique:
                if (!musique.Ouvert) { principal = "Spotify"; secondaire = Lang.T("pas lancé", "not running", "no abierto"); couleurPrincipale = couleurs.Discret; }
                else if (musique.Titre.Length == 0) { principal = "Spotify"; secondaire = Lang.T("rien en lecture", "nothing playing", "nada en reproducción"); couleurPrincipale = couleurs.Discret; }
                else
                {
                    principal = musique.Titre;
                    secondaire = musique.EnLecture ? musique.Artiste : Lang.T("en pause", "paused", "en pausa");
                    if (!musique.EnLecture) couleurPrincipale = couleurs.Discret;
                }
                break;
            case Module.Agenda:
                agenda.Resume(out principal, out secondaire);
                break;
            default:
                if (tibias.EnAttente && tibias.Courant != null)
                {
                    principal = tibias.Courant.Nom;
                    secondaire = tibias.Courant.Repetitions(tibias.Moitie);
                }
                else
                {
                    string l1, l2;
                    tibias.Statut(out l1, out l2);
                    principal = "Tibias";
                    secondaire = char.ToLower(l1[0]) + l1.Substring(1);
                    if (!tibias.EstActif) couleurPrincipale = couleurs.Discret;
                }
                break;
        }
    }

    // Largeur réservée à droite de l'en-tête par la pastille du pomodoro (0 si le minuteur est arrêté).
    // Sert aussi à décaler le petit pictogramme météo du fond de bulle, pour qu'il ne se fasse pas recouvrir par la pastille.
    int LargeurBadgeMin()
    {
        return !minuteur.Actif ? 0 : Mesure("00:00", fGras) + Px(24) + Px(8);
    }

    // La ligne toujours visible de la bulle : le morceau en cours (titre, artiste). Un clic dessus ou sur le buddy fait réciter le tamia.
    void Rangee(Graphics g, Dispo dd)
    {
        Rectangle r = dd.Rangee;
        string principal, secondaire;
        Color cp;
        ResumePilule(ModulePilule, out principal, out secondaire, out cp);
        int x = r.X + Px(14), fin = r.Right - Px(12);
        if (minuteur.Actif)
        {
            // Le temps restant du pomodoro, dans une pastille à droite de l'en-tête.
            int bw = Mesure("00:00", fGras) + Px(24);
            Rectangle br = new Rectangle(fin - bw, r.Y + (r.Height - Px(22)) / 2, bw, Px(22));
            Color cph = CouleurPhase;
            Dessin.Remplir(g, br, Px(11), Color.FromArgb(48, cph));
            Txt(g, TempsMinuteur(minuteur.Restant), fGras, br, minuteur.EnCours ? cph : couleurs.Discret, Centre);
            AjouterZone(br, "badge-min", null, NomPhase(minuteur.Phase));
            fin = br.X - Px(8);
        }
        if (dd.Buddy.Height < Px(48))
        {
            int lp = Mesure(principal, fGras);
            TexteFondu(g, principal, fGras, x, r.Y, fin, r.Height, cp, couleurs.Fond);
            if (x + lp + Px(6) < fin) TexteFondu(g, secondaire, fTexte, x + lp + Px(6), r.Y, fin, r.Height, couleurs.Discret, couleurs.Fond);
        }
        else
        {
            TexteFondu(g, principal, fTitre, x, r.Y + Px(8), fin, Px(22), cp, couleurs.Fond);
            TexteFondu(g, secondaire, fTexte, x, r.Y + Px(30), fin, Px(18), couleurs.Discret, couleurs.Fond);
        }
        string aide = Lang.T("Cliquer : le buddy résume tout", "Click: the buddy sums everything up", "Clic: el buddy lo resume todo")
            + (musique.Ouvert ? "" : Lang.T(" (Spotify n'est pas lancé)", " (Spotify is not running)", " (Spotify no está abierto)"));
        AjouterZone(r, "tamia", Reciter, aide);
        AjouterZone(dd.Buddy, "tamia", Reciter, aide);
    }

    // Précédent, lecture/pause, suivant : centrés sous la tête, visibles seulement au survol.
    int Controles(Graphics g, int y)
    {
        int hb = Px(32), lb = Px(28), ecart = Px(4);
        if (g == null) return y + hb + Px(4);
        Rectangle[] r = new Rectangle[3];
        int total = lb + ecart + hb + ecart + lb, x0 = (Px(Largeur) - total) / 2;
        r[0] = new Rectangle(x0, y, lb, hb);
        r[1] = new Rectangle(r[0].Right + ecart, y, hb, hb);
        r[2] = new Rectangle(r[1].Right + ecart, y, lb, hb);
        string[] ids = { "m-prec", "m-lect", "m-suiv" };
        float s = Px(12), trait = Math.Max(2f, Px(2));
        for (int i = 0; i <= 2; i += 2)
        {
            float cx = r[i].X + r[i].Width / 2f, cy = r[i].Y + r[i].Height / 2f;
            float t = s * (zonePressee == ids[i] ? 0.85f : 1f);
            using (SolidBrush b = new SolidBrush(zoneSurvolee == ids[i] ? couleurs.Texte : couleurs.Discret))
            {
                if (i == 0)
                {
                    g.FillRectangle(b, cx - t / 2, cy - t / 2, trait, t);
                    g.FillPolygon(b, new PointF[] { new PointF(cx + t / 2, cy - t / 2), new PointF(cx + t / 2, cy + t / 2), new PointF(cx - t / 2 + trait / 2, cy) });
                }
                else
                {
                    g.FillRectangle(b, cx + t / 2 - trait, cy - t / 2, trait, t);
                    g.FillPolygon(b, new PointF[] { new PointF(cx - t / 2, cy - t / 2), new PointF(cx - t / 2, cy + t / 2), new PointF(cx + t / 2 - trait / 2, cy) });
                }
            }
        }
        float d = r[1].Width * (zonePressee == ids[1] ? 0.9f : zoneSurvolee == ids[1] ? 1.06f : 1f);
        float lx = r[1].X + r[1].Width / 2f, ly = r[1].Y + r[1].Height / 2f;
        using (SolidBrush disque = new SolidBrush(couleurs.Texte)) g.FillEllipse(disque, lx - d / 2, ly - d / 2, d, d);
        using (SolidBrush icone = new SolidBrush(couleurs.Fond))
        {
            if (musique.EnLecture)
            {
                float lbar = s * 0.3f;
                g.FillRectangle(icone, lx - s * 0.4f, ly - s / 2, lbar, s);
                g.FillRectangle(icone, lx + s * 0.4f - lbar, ly - s / 2, lbar, s);
            }
            else
            {
                float o = s * 0.1f; // décalage optique du triangle
                g.FillPolygon(icone, new PointF[] { new PointF(lx - s * 0.38f + o, ly - s / 2), new PointF(lx - s * 0.38f + o, ly + s / 2), new PointF(lx + s * 0.5f + o, ly) });
            }
        }
        AjouterZone(r[0], ids[0], () => Commander(Commande.Precedent), Lang.T("Morceau précédent", "Previous track", "Pista anterior"));
        AjouterZone(r[1], ids[1], () => Commander(Commande.LecturePause), !musique.Ouvert ? Lang.T("Ouvrir Spotify", "Open Spotify", "Abrir Spotify") : musique.EnLecture ? Lang.T("Pause", "Pause", "Pausa") : Lang.T("Lecture", "Play", "Reproducir"));
        AjouterZone(r[2], ids[2], () => Commander(Commande.Suivant), Lang.T("Morceau suivant", "Next track", "Pista siguiente"));
        return y + hb + Px(4);
    }

    void Commander(Commande c) { if (CommandeMusique != null) CommandeMusique(c); }

    // ---------- Module agenda ----------
    int ModuleAgenda(Graphics g, int y)
    {
        int x0 = Px(10), w = Px(Largeur) - Px(20), droite = x0 + w - Px(6);
        if (agenda.Agendas.Count == 0)
        {
            Rectangle r = new Rectangle(x0, y, w, Px(46));
            if (g != null)
            {
                if (zoneSurvolee == "agenda-ajouter") Dessin.Remplir(g, r, Px(6), couleurs.Surligne);
                Txt(g, Lang.T("Ajouter ton agenda Google", "Add your Google calendar", "Añade tu calendario de Google"), fGras, new Rectangle(Px(16), r.Y + Px(5), w - Px(12), Px(18)), couleurs.Texte, LigneEllipse);
                Txt(g, Lang.T("Il te faudra son adresse secrète au format iCal.", "You will need its secret address in iCal format.", "Necesitarás su dirección secreta en formato iCal."), fPetit, new Rectangle(Px(16), r.Y + Px(24), w - Px(12), Px(16)), couleurs.Discret, LigneEllipse);
                AjouterZone(r, "agenda-ajouter", () => { if (AjouterAgenda != null) AjouterAgenda(); }, null);
            }
            return r.Bottom + Px(2);
        }

        if (agenda.RienDeLu)
        {
            if (agenda.Chargement || agenda.PremiereErreur == null)
            {
                if (g != null) Txt(g, Lang.T("Chargement de l'agenda…", "Loading calendar…", "Cargando el calendario…"), fTexte, new Rectangle(Px(16), y, w, Px(24)), couleurs.Discret, Ligne);
                y += Px(24);
            }
        }
        else
        {
            DateTime maintenant = DateTime.Now;
            int nbJours = 0;
            foreach (KeyValuePair<string, DateTime> jour in EtatAgenda.Jours(maintenant))
            {
                if (++nbJours > joursAffiches) break;
                DateTime date = jour.Value;
                if (g != null)
                {
                    Txt(g, jour.Key, fGras, new Rectangle(Px(16), y + Px(4), Px(150), Px(20)), couleurs.Texte, Ligne);
                    Txt(g, date.ToString("ddd d MMM", EtatAgenda.Fr), fPetit, new Rectangle(Px(170), y + Px(4), droite - Px(170), Px(20)), couleurs.Discret, Ligne | TextFormatFlags.Right);
                }
                y += Px(24);
                List<Evenement> liste = agenda.EvenementsDu(date);
                if (liste.Count == 0)
                {
                    if (g != null) Txt(g, Lang.T("Rien de prévu", "Nothing planned", "Nada previsto"), fPetit, new Rectangle(Px(24), y, w, Px(20)), couleurs.Discret, Ligne);
                    y += Px(20);
                    continue;
                }
                for (int i = 0; i < liste.Count && i < parJour; i++) y = LigneEvenement(g, liste[i], date, maintenant, y);
                if (liste.Count > parJour)
                {
                    Rectangle r = new Rectangle(x0, y, w, Px(20));
                    if (g != null)
                    {
                        string id = "autres-" + date.ToString("MMdd");
                        if (zoneSurvolee == id) Dessin.Remplir(g, r, Px(5), couleurs.Surligne);
                        int n = liste.Count - parJour;
                        Txt(g, "+" + n + Lang.T(" autre", " more", " más") + (n > 1 && Lang.Code == 0 ? "s" : ""), fPetit, new Rectangle(Px(24), r.Y, w, r.Height), couleurs.Discret, Ligne);
                        AjouterZone(r, id, () => { if (OuvrirJour != null) OuvrirJour(date); }, Lang.T("Voir ce jour dans Google Agenda", "View this day in Google Calendar", "Ver este día en Google Calendar"));
                    }
                    y += Px(20);
                }
            }
        }
        foreach (AgendaSource a in agenda.Agendas)
        {
            if (a.Erreur == null) continue;
            if (g != null) Txt(g, a.Nom + " : " + a.Erreur, fPetit, new Rectangle(Px(16), y + Px(2), w - Px(6), Px(18)), couleurs.Erreur, LigneEllipse);
            y += Px(22);
        }
        return y + Px(2);
    }

    int LigneEvenement(Graphics g, Evenement e, DateTime jour, DateTime maintenant, int y)
    {
        Rectangle r = new Rectangle(Px(10), y, Px(Largeur) - Px(20), Px(22));
        if (g == null) return r.Bottom;
        bool enCours = !e.Journee && e.Debut <= maintenant && e.Fin > maintenant;
        bool passe = !e.Journee && (e.Fin > e.Debut ? e.Fin <= maintenant : e.Debut < maintenant);
        string id = "ev-" + jour.ToString("MMdd") + "-" + e.Debut.Ticks + "-" + e.Titre.GetHashCode();
        bool surligne = enCours || zoneSurvolee == id;
        Color fond = surligne ? couleurs.Surligne : couleurs.Fond;
        if (surligne) Dessin.Remplir(g, r, Px(5), fond);
        int cy = r.Y + r.Height / 2;
        Dessin.Remplir(g, new Rectangle(Px(16), cy - Px(6), Px(3), Px(12)), Px(1), passe ? Color.FromArgb(110, e.Couleur) : e.Couleur);
        string heure = e.Journee ? Lang.T("Journée", "All day", "Día") : e.Debut < jour ? Lang.T("suite", "cont.", "cont.") : e.Debut.ToString("HH:mm");
        Txt(g, heure, fTexte, new Rectangle(Px(24), r.Y, Px(54), r.Height), couleurs.Discret, Ligne);
        int fin = r.Right - Px(6);
        if (enCours)
        {
            string encours = Lang.T("en cours", "ongoing", "en curso");
            int l = Mesure(encours, fPetit);
            Txt(g, encours, fPetit, new Rectangle(fin - l, r.Y, l, r.Height), couleurs.Discret, Ligne);
            fin -= l + Px(8);
        }
        TexteFondu(g, e.Titre, enCours ? fGras : fTexte, Px(82), r.Y, fin, r.Height, passe ? couleurs.Discret : couleurs.Texte, fond);
        DateTime j = jour;
        AjouterZone(r, id, () => { if (OuvrirJour != null) OuvrirJour(j); }, EtatAgenda.Details(e));
        return r.Bottom;
    }

    // ---------- Module météo ----------
    bool FondMeteo { get { return meteo.Pret && reglages.Oui("Meteo.Fond", true); } }

    static string MajusculeInitiale(string s) { return s.Length == 0 ? s : char.ToUpper(s[0], Lang.Culture) + s.Substring(1); }

    int ModuleMeteo(Graphics g, int y)
    {
        int x = Px(16), w = Px(Largeur) - Px(32);
        if (!meteo.Configuree)
        {
            Rectangle r = new Rectangle(Px(10), y, Px(Largeur) - Px(20), Px(46));
            if (g != null)
            {
                if (zoneSurvolee == "meteo-ville") Dessin.Remplir(g, r, Px(6), couleurs.Surligne);
                Txt(g, Lang.T("Choisir ta ville", "Choose your city", "Elige tu ciudad"), fGras, new Rectangle(x, r.Y + Px(5), w, Px(18)), couleurs.Texte, LigneEllipse);
                Txt(g, Lang.T("La météo vient d'Open-Meteo, sans compte.", "The weather comes from Open-Meteo, no account needed.", "El tiempo viene de Open-Meteo, sin cuenta."), fPetit, new Rectangle(x, r.Y + Px(24), w, Px(16)), couleurs.Discret, LigneEllipse);
                AjouterZone(r, "meteo-ville", () => { if (ChoisirVille != null) ChoisirVille(); }, null);
            }
            return r.Bottom + Px(2);
        }
        if (!meteo.Pret)
        {
            string message = meteo.Erreur != null
                ? Lang.T("Météo indisponible : ", "Weather unavailable: ", "Tiempo no disponible: ") + meteo.Erreur
                    + Lang.T(". Nouvel essai dans quelques minutes.", ". Trying again in a few minutes.", ". Nuevo intento en unos minutos.")
                : Lang.T("Chargement de la météo…", "Loading weather…", "Cargando el tiempo…");
            y += Paragraphe(g, message, fTexte, x, y, w, meteo.Erreur != null ? couleurs.Erreur : couleurs.Discret) + Px(6);
            return y;
        }
        int hIcone = Px(48);
        if (g != null)
        {
            Dessin.Meteo(g, new RectangleF(x, y, hIcone, hIcone), meteo.Code, meteo.Jour, couleurs.Discret, 235);
            Txt(g, ((int)Math.Round(meteo.Temp)) + "°", fGrand, new Rectangle(x + Px(58), y, Px(70), Px(30)), couleurs.Texte, Ligne);
            Txt(g, Dessin.DecrireMeteo(meteo.Code), fTexte, new Rectangle(x + Px(58), y + Px(28), w - Px(58), Px(20)), couleurs.Discret, LigneEllipse);
            Txt(g, meteo.Ville, fGras, new Rectangle(x + Px(128), y, w - Px(128), Px(22)), couleurs.Texte, LigneEllipse | TextFormatFlags.Right);
            Txt(g, Lang.T("Vent ", "Wind ", "Viento ") + (int)Math.Round(meteo.Vent) + " km/h", fPetit, new Rectangle(x + Px(128), y + Px(22), w - Px(128), Px(18)), couleurs.Discret, LigneEllipse | TextFormatFlags.Right);
        }
        y += hIcone + Px(8);
        for (int i = 0; i < meteo.Previsions.Count && i < 3; i++)
        {
            Prevision p = meteo.Previsions[i];
            if (g != null)
            {
                string jour = i == 0 ? Lang.T("Aujourd'hui", "Today", "Hoy") : i == 1 ? Lang.T("Demain", "Tomorrow", "Mañana") : MajusculeInitiale(p.Jour.ToString("dddd", Lang.Culture));
                Txt(g, jour, fTexte, new Rectangle(x, y, Px(120), Px(24)), couleurs.Texte, LigneEllipse);
                Dessin.Meteo(g, new RectangleF(x + Px(130), y + Px(3), Px(18), Px(18)), p.Code, true, couleurs.Discret, 235);
                Txt(g, ((int)Math.Round(p.Min)) + "° / " + ((int)Math.Round(p.Max)) + "°", fTexte, new Rectangle(x + Px(160), y, w - Px(160), Px(24)), couleurs.Discret, Ligne | TextFormatFlags.Right);
            }
            y += Px(24);
        }
        Rectangle rv = new Rectangle(Px(10), y + Px(2), Px(Largeur) - Px(20), Px(22));
        if (g != null)
        {
            if (zoneSurvolee == "meteo-ville") Dessin.Remplir(g, rv, Px(5), couleurs.Surligne);
            Txt(g, Lang.T("Changer de ville…", "Change city…", "Cambiar de ciudad…"), fPetit, new Rectangle(x, rv.Y, w, rv.Height), couleurs.Discret, Ligne);
            AjouterZone(rv, "meteo-ville", () => { if (ChoisirVille != null) ChoisirVille(); }, null);
        }
        return rv.Bottom + Px(4);
    }

    // ---------- Module bloc-notes ----------
    // La page ne dessine que son cadre et une ligne d'aide : la saisie est une vraie zone de texte posée par-dessus.
    int ModuleNotes(Graphics g, int y)
    {
        Rectangle zone = new Rectangle(Px(12), y, Px(Largeur) - Px(24), Px(150));
        if (g != null)
        {
            zoneNotes = new Rectangle(zone.X + origine.X, zone.Y + origine.Y, zone.Width, zone.Height);
            string aide = erreurNotes != null ? erreurNotes
                : Lang.T("Enregistré tout seul quand tu quittes la bulle.", "Saved automatically when you leave the bubble.", "Se guarda solo al salir de la burbuja.");
            Txt(g, aide, fPetit, new Rectangle(zone.X, zone.Bottom + Px(4), zone.Width, Px(18)), erreurNotes != null ? couleurs.Erreur : couleurs.Discret, LigneEllipse);
        }
        return zone.Bottom + Px(28);
    }

    static Color Opaque(Color c) { return Color.FromArgb(255, c.R, c.G, c.B); }

    // Montre la zone de saisie quand la page Notes est dépliée ; la cache et enregistre sinon.
    void SynchroNotes()
    {
        bool voulu = deplie && Page == Module.Notes && !zoneNotes.IsEmpty && d != null && Visible && !IsDisposed;
        if (voulu)
        {
            if (carnet == null) CreerCarnet();
            carnet.BackColor = Opaque(couleurs.Bordure);
            carnet.Saisie.BackColor = Opaque(couleurs.Fond);
            carnet.Saisie.ForeColor = Opaque(couleurs.Texte);
            Rectangle r = new Rectangle(d.Fenetre.X + zoneNotes.X, d.Fenetre.Y + zoneNotes.Y, zoneNotes.Width, zoneNotes.Height);
            if (carnet.Bounds != r) carnet.Bounds = r;
            if (!carnet.Visible) carnet.Show(this); // détenue par le widget : elle reste au-dessus de lui
        }
        else if (carnet != null && carnet.Visible)
        {
            EnregistrerNotes();
            carnet.Hide();
        }
    }

    void CreerCarnet()
    {
        carnet = new FenetreCarnet();
        string texte = Carnet.Lire();
        if (texte == null)
        {
            // Le fichier existe mais ne se lit pas : on le laisse intact et on bloque la saisie plutôt que de l'écraser.
            notesIllisibles = true;
            erreurNotes = Lang.T("Carnet illisible : le fichier notes.txt est verrouillé ou protégé. Ferme le programme qui l'utilise, puis rouvre la bulle.",
                "Notebook unreadable: notes.txt is locked or protected. Close the program that uses it, then reopen the bubble.",
                "Cuaderno ilegible: notes.txt está bloqueado o protegido. Cierra el programa que lo usa y reabre la burbuja.");
            texte = "";
            carnet.Saisie.ReadOnly = true;
        }
        notesEnregistrees = texte;
        carnet.Saisie.Text = texte;
        carnet.Saisie.SelectionStart = texte.Length;
        carnet.Saisie.TextChanged += delegate { sauvegardeNotes.Stop(); sauvegardeNotes.Start(); }; // enregistre 4 s après la dernière frappe
    }

    public void EnregistrerNotes()
    {
        sauvegardeNotes.Stop();
        if (carnet == null || notesIllisibles) return;
        string texte = carnet.Saisie.Text;
        if (texte == notesEnregistrees) return;
        try
        {
            Carnet.Ecrire(texte);
            notesEnregistrees = texte;
            erreurNotes = null;
        }
        catch
        {
            erreurNotes = Lang.T("Notes non enregistrées : le disque ou le dossier est inaccessible. Libère de la place ou vérifie les droits de %APPDATA%.",
                "Notes not saved: the disk or the folder is not reachable. Free some space or check the rights on %APPDATA%.",
                "Notas sin guardar: el disco o la carpeta no es accesible. Libera espacio o revisa los permisos de %APPDATA%.");
            parole.Forcer(Lang.T("Je n'arrive pas à enregistrer tes notes. Réessaie dans un instant.", "I cannot save your notes. Try again in a moment.", "No puedo guardar tus notas. Inténtalo de nuevo en un momento."), 8000);
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) ReglerRaccourcis(false);
        if (!Visible && carnet != null && carnet.Visible) { EnregistrerNotes(); carnet.Hide(); }
    }

    // ---------- Module minuteur (pomodoro) ----------
    string NomPhase(PhaseMin p)
    {
        return p == PhaseMin.Travail ? Lang.T("Travail", "Focus", "Trabajo") : p == PhaseMin.Pause ? Lang.T("Pause", "Break", "Descanso")
            : p == PhaseMin.PauseLongue ? Lang.T("Pause longue", "Long break", "Descanso largo") : Lang.T("Prêt", "Ready", "Listo");
    }

    Color CouleurPhase { get { return minuteur.Phase == PhaseMin.Travail ? Color.FromArgb(229, 83, 61) : Palette.Sarcelle; } }

    static string TempsMinuteur(TimeSpan t)
    {
        int s = (int)Math.Ceiling(t.TotalSeconds);
        if (s < 0) s = 0;
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    int ModuleMinuteur(Graphics g, int y)
    {
        int x = Px(16), w = Px(Largeur) - Px(32);
        bool actif = minuteur.Actif;
        TimeSpan reste = actif ? minuteur.Restant : TimeSpan.FromMinutes(Minuteur.Travail);
        Color c = actif ? CouleurPhase : couleurs.Discret;
        if (g != null)
        {
            Txt(g, TempsMinuteur(reste), fMinuteur, new Rectangle(x, y, w, Px(48)), actif ? couleurs.Texte : couleurs.Discret, Centre);
            string detail = NomPhase(minuteur.Phase);
            if (actif && minuteur.Phase == PhaseMin.Travail) detail += Lang.T(" · séance ", " · session ", " · sesión ") + minuteur.Cycle + "/4";
            if (actif && !minuteur.EnCours) detail += Lang.T(" · en pause", " · paused", " · en pausa");
            Txt(g, detail, fTexte, new Rectangle(x, y + Px(48), w, Px(20)), c, Centre);
            Rectangle barre = new Rectangle(x, y + Px(74), w, Px(4));
            Dessin.Remplir(g, barre, Px(2), couleurs.Bordure);
            if (actif)
            {
                double fait = 1 - reste.TotalSeconds / minuteur.DureePhase.TotalSeconds;
                int largeur = (int)(barre.Width * Math.Max(0, Math.Min(1, fait)));
                if (largeur >= Px(4)) Dessin.Remplir(g, new Rectangle(barre.X, barre.Y, largeur, barre.Height), Px(2), c);
            }
        }
        y += Px(88);
        List<BoutonDef> b = new List<BoutonDef>();
        if (!actif) b.Add(Def(Lang.T("Démarrer", "Start", "Iniciar"), 0, "min-go", minuteur.Demarrer, Lang.T("25 minutes de travail", "25 minutes of focus", "25 minutos de trabajo")));
        else
        {
            if (minuteur.EnCours) b.Add(Def(Lang.T("Pause", "Pause", "Pausa"), 1, "min-pause", minuteur.Pause, null));
            else b.Add(Def(Lang.T("Reprendre", "Resume", "Reanudar"), 0, "min-go", minuteur.Demarrer, null));
            b.Add(Def(Lang.T("Passer", "Skip", "Saltar"), 1, "min-skip", minuteur.Passer, Lang.T("Passer à la phase suivante", "Go to the next phase", "Pasar a la fase siguiente")));
            b.Add(Def(Lang.T("Remettre à zéro", "Reset", "Reiniciar"), 2, "min-raz", minuteur.Raz, null));
        }
        y = Boutons(g, y, b);
        return y + Px(6);
    }

    // ---------- Module tibias ----------
    int ModuleTibias(Graphics g, int y)
    {
        int x = Px(16), w = Px(Largeur) - Px(32);
        List<BoutonDef> b = new List<BoutonDef>();
        Exercice e = tibias.Courant;
        switch (tibias.Vue)
        {
            case VueTibias.Alerte:
                if (e == null) break;
                if (g != null) Txt(g, e.Nom, fTitre, new Rectangle(x, y, w, Px(22)), couleurs.Texte, LigneEllipse);
                y += Px(22);
                if (g != null) Txt(g, e.Repetitions(tibias.Moitie), fGrand, new Rectangle(x, y, w, Px(30)), couleurs.Texte, LigneEllipse);
                y += Px(32);
                y += Paragraphe(g, e.Consigne, fTexte, x, y, w, couleurs.Texte) + Px(4);
                if (e.Option.Length > 0) y += Paragraphe(g, e.Option, fPetit, x, y, w, couleurs.Discret) + Px(4);
                if (tibias.Moitie) y += Paragraphe(g, "Première semaine : répétitions réduites de moitié.", fPetit, x, y, w, couleurs.Discret) + Px(4);
                if (tibias.Insiste) y += Paragraphe(g, "Allez, juste 30 secondes ?", fGras, x, y + Px(2), w, couleurs.Ambre) + Px(6);
                y += Px(6);
                b.Add(Def("Fait", 0, "t-fait", tibias.Fait, "Enregistrer la série"));
                b.Add(Def("Plus tard", 1, "t-tard", tibias.PlusTard, "Rappel dans 10 minutes"));
                if (DateTime.Now >= tibias.PasserVisibleA) b.Add(Def("Passer", 2, "t-passer", tibias.Passer, null));
                y = Boutons(g, y, b);
                break;

            case VueTibias.Raison:
                if (g != null) Txt(g, "Pourquoi tu passes ?", fTitre, new Rectangle(x, y, w, Px(22)), couleurs.Texte, LigneEllipse);
                y += Px(30);
                string[,] raisons = { { "Réunion", "reunion" }, { "Pas le temps", "temps" }, { "Douleur", "douleur" }, { "Pas envie", "envie" }, { "Autre", "autre" } };
                for (int i = 0; i < raisons.GetLength(0); i++)
                {
                    string raison = raisons[i, 1];
                    b.Add(Def(raisons[i, 0], 1, "t-r-" + raison, () => tibias.Raison(raison), null));
                }
                b.Add(Def("Retour", 2, "t-retour", tibias.RetourAlerte, null));
                y = Boutons(g, y, b);
                break;

            case VueTibias.Douleur:
                if (g != null) Txt(g, "Écoute tes tibias", fTitre, new Rectangle(x, y, w, Px(22)), couleurs.Texte, LigneEllipse);
                y += Px(26);
                y += Paragraphe(g, "Note la douleur de 0 à 10 et applique la règle des feux :", fTexte, x, y, w, couleurs.Texte) + Px(6);
                y = Feu(g, y, Palette.FeuVert, "Vert, 0 à 2 : tu peux continuer normalement.");
                y = Feu(g, y, Palette.FeuOrange, "Orange, 3 à 5 : allège, moins de répétitions, et surveille.");
                y = Feu(g, y, Palette.FeuRouge, "Rouge, plus de 5, douleur qui dure jusqu'au lendemain ou point précis sur l'os : arrête et consulte un médecin.");
                y += Px(4);
                b.Add(Def("Compris", 0, "t-compris", tibias.Compris, null));
                y = Boutons(g, y, b);
                break;

            case VueTibias.Revoir:
                if (g != null) Txt(g, "On adapte le programme ?", fTitre, new Rectangle(x, y, w, Px(22)), couleurs.Texte, LigneEllipse);
                y += Px(26);
                y += Paragraphe(g, "Tu as passé plus d'une alerte sur deux ces trois derniers jours. Un programme plus léger vaut mieux qu'un programme ignoré.", fTexte, x, y, w, couleurs.Texte) + Px(10);
                if (tibias.PeutAlleger)
                    b.Add(Def("Moins d'alertes", 1, "t-moins-alertes", tibias.MoinsAlertes, "Une alerte toutes les " + tibias.IntervalleSuivant + " min"));
                b.Add(Def("Moins de répétitions", 1, "t-moins-reps", tibias.MoinsRepetitions, "Environ 30 % de répétitions en moins"));
                b.Add(Def("Autres exercices", 1, "t-exercices", () => { tibias.Fermer(); if (OuvrirReglagesTibias != null) OuvrirReglagesTibias(); }, "Ouvrir les réglages des rappels"));
                b.Add(Def("Garder ainsi", 2, "t-garder", tibias.Fermer, null));
                y = Boutons(g, y, b);
                break;

            default:
                string l1, l2;
                tibias.Statut(out l1, out l2);
                if (g != null) Txt(g, l1, fTitre, new Rectangle(x, y, w, Px(22)), couleurs.Texte, LigneEllipse);
                y += Px(24);
                y += Paragraphe(g, l2, fTexte, x, y, w, couleurs.Discret) + Px(10);
                if (choixPause)
                {
                    b.Add(Def("1 h", 1, "t-p1", () => { tibias.Pause(DateTime.Now.AddHours(1)); choixPause = false; }, null));
                    b.Add(Def("2 h", 1, "t-p2", () => { tibias.Pause(DateTime.Now.AddHours(2)); choixPause = false; }, null));
                    b.Add(Def("Jusqu'à demain", 1, "t-pj", () => { tibias.Pause(DateTime.Today.AddDays(1)); choixPause = false; }, null));
                    b.Add(Def("Annuler", 2, "t-pa", () => { choixPause = false; }, null));
                }
                else
                {
                    if (tibias.ExercicesActifs) b.Add(Def("Faire un exercice", 1, "t-maintenant", tibias.Declencher, "Lancer un exercice tout de suite"));
                    if (tibias.EnPause) b.Add(Def("Reprendre", 1, "t-reprendre", tibias.Reprendre, null));
                    else b.Add(Def("Pause…", 1, "t-pause", () => { choixPause = true; }, "Suspendre les rappels"));
                    b.Add(Def("Réglages", 2, "t-reglages", () => { if (OuvrirReglagesTibias != null) OuvrirReglagesTibias(); }, null));
                }
                y = Boutons(g, y, b);
                break;
        }
        return y + Px(6);
    }

    int Feu(Graphics g, int y, Color couleur, string texte)
    {
        int x = Px(16), d = Px(8);
        if (g != null) using (SolidBrush b = new SolidBrush(couleur)) g.FillEllipse(b, x, y + Px(5), d, d);
        int h = Paragraphe(g, texte, fTexte, x + Px(16), y, Px(Largeur) - Px(32) - Px(16), couleurs.Texte);
        return y + Math.Max(h, Px(18)) + Px(6);
    }
}

// ---------- Fenêtre de choix de la ville (météo) ----------
class FenetreVille : Form
{
    readonly TextBox saisie = new TextBox();
    readonly ListBox liste = new ListBox();
    readonly Label etat = new Label();
    readonly Button ok = new Button(), chercher = new Button();
    List<Lieu> lieux = new List<Lieu>();
    readonly float k;
    public Lieu Choix;

    int Px(double v) { return (int)Math.Round(v * k); }

    public FenetreVille(float echelle, string actuelle)
    {
        k = echelle;
        Text = Lang.T("Choisir une ville", "Choose a city", "Elegir una ciudad");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(Px(420), Px(300));

        Label aide = new Label();
        aide.Text = Lang.T("Écris le nom de ta ville, puis clique sur Rechercher. Ce nom est envoyé à Open-Meteo, un service gratuit, pour trouver ses coordonnées.",
            "Type the name of your city, then click Search. The name is sent to Open-Meteo, a free service, to find its coordinates.",
            "Escribe el nombre de tu ciudad y pulsa Buscar. El nombre se envía a Open-Meteo, un servicio gratuito, para hallar sus coordenadas.");
        aide.SetBounds(Px(16), Px(12), Px(388), Px(44));
        saisie.SetBounds(Px(16), Px(62), Px(290), Px(24));
        saisie.Text = actuelle;
        chercher.Text = Lang.T("Rechercher", "Search", "Buscar");
        chercher.SetBounds(Px(314), Px(60), Px(90), Px(28));
        liste.SetBounds(Px(16), Px(98), Px(388), Px(120));
        etat.ForeColor = SystemColors.GrayText;
        etat.SetBounds(Px(16), Px(222), Px(388), Px(34));
        ok.Text = Lang.T("Choisir", "Choose", "Elegir");
        ok.Enabled = false;
        ok.SetBounds(Px(224), Px(262), Px(84), Px(28));
        Button annuler = new Button();
        annuler.Text = Lang.T("Annuler", "Cancel", "Cancelar");
        annuler.DialogResult = DialogResult.Cancel;
        annuler.SetBounds(Px(320), Px(262), Px(84), Px(28));

        chercher.Click += delegate { Chercher(); };
        liste.SelectedIndexChanged += delegate { ok.Enabled = liste.SelectedIndex >= 0; };
        liste.DoubleClick += delegate { Valider(); };
        ok.Click += delegate { Valider(); };

        Controls.AddRange(new Control[] { aide, saisie, chercher, liste, etat, ok, annuler });
        AcceptButton = chercher;
        CancelButton = annuler;
    }

    void Valider()
    {
        if (liste.SelectedIndex < 0 || liste.SelectedIndex >= lieux.Count) return;
        Choix = lieux[liste.SelectedIndex];
        DialogResult = DialogResult.OK;
    }

    void Chercher()
    {
        string nom = saisie.Text.Trim();
        if (nom.Length < 2)
        {
            etat.Text = Lang.T("Écris au moins deux lettres du nom de la ville.", "Type at least two letters of the city name.", "Escribe al menos dos letras del nombre de la ciudad.");
            return;
        }
        etat.Text = Lang.T("Recherche…", "Searching…", "Buscando…");
        etat.Refresh();
        Cursor = Cursors.WaitCursor;
        try
        {
            lieux = EtatMeteo.Chercher(nom);
            liste.Items.Clear();
            foreach (Lieu l in lieux) liste.Items.Add(l.Libelle);
            if (lieux.Count == 0)
                etat.Text = Lang.T("Aucune ville trouvée. Vérifie l'orthographe ou essaie un nom plus court.", "No city found. Check the spelling or try a shorter name.", "No se encontró ninguna ciudad. Revisa la ortografía o prueba un nombre más corto.");
            else { etat.Text = ""; liste.SelectedIndex = 0; }
        }
        catch (Exception ex)
        {
            etat.Text = Lang.T("Recherche impossible : ", "Search failed: ", "Búsqueda imposible: ") + Telechargement.DecrireService(ex)
                + Lang.T(". Réessaie dans un instant.", ". Try again in a moment.", ". Inténtalo de nuevo en un momento.");
        }
        finally { Cursor = Cursors.Default; }
    }
}

// ---------- Fenêtre d'ajout d'un agenda ----------
class FenetreAjout : Form
{
    public readonly TextBox Nom = new TextBox(), Adresse = new TextBox();
    readonly float k;

    int Px(double v) { return (int)Math.Round(v * k); }

    public FenetreAjout(float echelle, int dejaPresents)
    {
        k = echelle;
        Text = Lang.T("Ajouter un agenda", "Add a calendar", "Añadir un calendario");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(Px(460), Px(262));

        Label aide = new Label();
        aide.Text = Lang.T("Dans Google Agenda sur le web : Paramètres (roue dentée), choisis l'agenda dans la colonne de gauche, "
            + "puis « Intégrer l'agenda ». Copie l'« Adresse secrète au format iCal » et colle-la ci-dessous.",
            "In Google Calendar on the web: Settings (gear icon), pick the calendar in the left column, "
            + "then \"Integrate calendar\". Copy the \"Secret address in iCal format\" and paste it below.",
            "En Google Calendar en la web: Configuración (rueda dentada), elige el calendario en la columna izquierda "
            + "y luego «Integrar el calendario». Copia la «Dirección secreta en formato iCal» y pégala abajo.");
        aide.SetBounds(Px(16), Px(14), Px(428), Px(50));

        Label lNom = new Label();
        lNom.Text = Lang.T("Nom affiché", "Display name", "Nombre mostrado");
        lNom.SetBounds(Px(16), Px(70), Px(428), Px(18));
        Nom.SetBounds(Px(16), Px(90), Px(428), Px(24));
        Nom.Text = dejaPresents == 0 ? Lang.T("Perso", "Personal", "Personal") : Lang.T("Agenda ", "Calendar ", "Agenda ") + (dejaPresents + 1);

        Label lAdresse = new Label();
        lAdresse.Text = Lang.T("Adresse secrète au format iCal", "Secret address in iCal format", "Dirección secreta en formato iCal");
        lAdresse.SetBounds(Px(16), Px(124), Px(428), Px(18));
        Adresse.SetBounds(Px(16), Px(144), Px(428), Px(24));
        try
        {
            string presse = Clipboard.GetText().Trim();
            if (presse.IndexOf(".ics", StringComparison.OrdinalIgnoreCase) >= 0 && !presse.Contains(" ")) Adresse.Text = presse;
        }
        catch { }

        Label note = new Label();
        note.Text = Lang.T("Cette adresse donne accès à tout l'agenda. Elle reste chiffrée sur ce poste, lisible par ton seul compte Windows.",
            "This address gives access to the whole calendar. It stays encrypted on this computer, readable only by your Windows account.",
            "Esta dirección da acceso a todo el calendario. Permanece cifrada en este equipo, legible solo por tu cuenta de Windows.");
        note.ForeColor = SystemColors.GrayText;
        note.SetBounds(Px(16), Px(176), Px(428), Px(34));

        Button ajouter = new Button();
        ajouter.Text = Lang.T("Ajouter", "Add", "Añadir");
        ajouter.SetBounds(Px(268), Px(222), Px(84), Px(28));
        ajouter.Click += delegate
        {
            string a = Adresse.Text.Trim();
            if (!a.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !a.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, Lang.T("L'adresse doit commencer par https:// (celle qu'affiche Google Agenda).", "The address must start with https:// (the one Google Calendar shows).", "La dirección debe empezar por https:// (la que muestra Google Calendar)."),
                    Lang.T("Ajouter un agenda", "Add a calendar", "Añadir un calendario"));
                return;
            }
            if (Telechargement.EstPublique(a) && MessageBox.Show(this,
                    Lang.T("C'est l'adresse publique de l'agenda. Google ne la sert que si l'agenda est rendu public.\n\n"
                    + "Il faut l'« Adresse secrète au format iCal », juste en dessous dans « Intégrer l'agenda ». "
                    + "Si elle n'apparaît pas, l'agenda appartient à quelqu'un d'autre : c'est son propriétaire qui la voit.\n\n"
                    + "Utiliser quand même cette adresse publique ?",
                    "This is the calendar's public address. Google only serves it if the calendar is made public.\n\n"
                    + "You need the \"Secret address in iCal format\", just below in \"Integrate calendar\". "
                    + "If it does not appear, the calendar belongs to someone else: only its owner can see it.\n\n"
                    + "Use this public address anyway?",
                    "Esta es la dirección pública del calendario. Google solo la sirve si el calendario es público.\n\n"
                    + "Hace falta la «Dirección secreta en formato iCal», justo debajo en «Integrar el calendario». "
                    + "Si no aparece, el calendario es de otra persona: solo su propietario la ve.\n\n"
                    + "¿Usar esta dirección pública de todos modos?"),
                    Lang.T("Ajouter un agenda", "Add a calendar", "Añadir un calendario"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (Nom.Text.Trim().Length == 0) Nom.Text = Lang.T("Agenda", "Calendar", "Agenda");
            DialogResult = DialogResult.OK;
        };

        Button annuler = new Button();
        annuler.Text = Lang.T("Annuler", "Cancel", "Cancelar");
        annuler.DialogResult = DialogResult.Cancel;
        annuler.SetBounds(Px(360), Px(222), Px(84), Px(28));

        Controls.AddRange(new Control[] { aide, lNom, Nom, lAdresse, Adresse, note, ajouter, annuler });
        AcceptButton = ajouter;
        CancelButton = annuler;
    }
}

// ---------- Réglages des rappels tibias ----------
class FenetreReglagesTibias : Form
{
    readonly float k;
    readonly Reglages r;
    readonly Tibias t;
    readonly ComboBox intervalle = new ComboBox(), son = new ComboBox();
    readonly NumericUpDown debut, fin;
    readonly CheckBox[] jours = new CheckBox[7];
    readonly TrackBar volume = new TrackBar();
    readonly CheckBox muet = new CheckBox(), premiere = new CheckBox();
    readonly List<CheckBox> actifs = new List<CheckBox>();
    readonly List<NumericUpDown> series = new List<NumericUpDown>(), nombres = new List<NumericUpDown>();

    int Px(double v) { return (int)Math.Round(v * k); }

    Label Etiquette(string texte, int x, int y, int w)
    {
        Label l = new Label();
        l.Text = texte;
        l.TextAlign = ContentAlignment.MiddleLeft;
        l.SetBounds(Px(x), Px(y), Px(w), Px(24));
        Controls.Add(l);
        return l;
    }

    NumericUpDown Nombre(int min, int max, int valeur, int x, int y, int w)
    {
        NumericUpDown n = new NumericUpDown();
        n.Minimum = min;
        n.Maximum = max;
        n.Value = Math.Max(min, Math.Min(max, valeur));
        n.SetBounds(Px(x), Px(y), Px(w), Px(24));
        Controls.Add(n);
        return n;
    }

    public FenetreReglagesTibias(float echelle, Reglages reglages, Tibias tibias)
    {
        k = echelle; r = reglages; t = tibias;
        Text = "Rappels tibias";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);

        int y = 14;
        Etiquette("Intervalle entre les alertes", 16, y, 210);
        intervalle.DropDownStyle = ComboBoxStyle.DropDownList;
        intervalle.Items.AddRange(new object[] { "30 min", "45 min", "1 h", "1 h 30", "2 h" });
        intervalle.SelectedIndex = Math.Max(0, Array.IndexOf(Tibias.Intervalles, t.Intervalle));
        intervalle.SetBounds(Px(232), Px(y), Px(120), Px(24));
        Controls.Add(intervalle);

        y += 34;
        Etiquette("Plage horaire", 16, y, 210);
        debut = Nombre(0, 23, t.HeureDebut, 232, y, 52);
        Etiquette("h à", 288, y, 30);
        fin = Nombre(1, 24, t.HeureFin, 320, y, 52);
        Etiquette("h", 376, y, 20);

        y += 34;
        Etiquette("Jours actifs", 16, y, 210);
        y += 26;
        string[] noms = { "lun.", "mar.", "mer.", "jeu.", "ven.", "sam.", "dim." };
        for (int i = 0; i < 7; i++)
        {
            jours[i] = new CheckBox();
            jours[i].Text = noms[i];
            jours[i].Checked = t.Jours[i] == '1';
            jours[i].SetBounds(Px(16 + i * 62), Px(y), Px(60), Px(24));
            Controls.Add(jours[i]);
        }

        y += 38;
        Etiquette("Son", 16, y, 210);
        son.DropDownStyle = ComboBoxStyle.DropDownList;
        son.Items.AddRange(Son.Noms);
        son.SelectedIndex = Math.Max(0, Math.Min(Son.Noms.Length - 1, r.Entier("Tib.Son", 0)));
        son.SetBounds(Px(232), Px(y), Px(120), Px(24));
        Controls.Add(son);
        Button ecouter = new Button();
        ecouter.Text = "Écouter";
        ecouter.SetBounds(Px(358), Px(y - 1), Px(86), Px(27));
        ecouter.Click += delegate { Son.Jouer(son.SelectedIndex, volume.Value); };
        Controls.Add(ecouter);

        y += 34;
        Etiquette("Volume", 16, y, 210);
        volume.Minimum = 0;
        volume.Maximum = 100;
        volume.TickFrequency = 10;
        volume.Value = Math.Max(0, Math.Min(100, r.Entier("Tib.Volume", 60)));
        volume.SetBounds(Px(226), Px(y - 4), Px(224), Px(32));
        Controls.Add(volume);

        y += 36;
        muet.Text = "Muet (pour les réunions)";
        muet.Checked = t.Muet;
        muet.SetBounds(Px(16), Px(y), Px(420), Px(24));
        Controls.Add(muet);

        y += 30;
        premiere.Text = "Mode première semaine : répétitions réduites de moitié pendant 7 jours";
        premiere.Checked = t.Moitie;
        premiere.SetBounds(Px(16), Px(y), Px(430), Px(24));
        Controls.Add(premiere);

        y += 38;
        Label titre = Etiquette("Exercices", 16, y, 300);
        titre.Font = new Font("Segoe UI Semibold", 9f);
        y += 28;
        foreach (Exercice e in t.Exercices)
        {
            CheckBox c = new CheckBox();
            c.Text = e.Nom;
            c.Checked = e.Actif;
            c.SetBounds(Px(16), Px(y), Px(212), Px(24));
            Controls.Add(c);
            actifs.Add(c);
            int xn = 232;
            if (e.SeriesDefaut > 1)
            {
                series.Add(Nombre(1, 10, e.Series, 232, y, 46));
                Etiquette("×", 282, y, 16);
                xn = 300;
            }
            else series.Add(null);
            nombres.Add(Nombre(1, e.Unite == "s" ? 600 : 200, e.Nombre, xn, y, 58));
            string unite = e.Unite.Length == 0 ? "répétitions" : e.Unite == "s" ? "secondes" : e.Unite;
            if (e.ParPied) unite += " par pied";
            Etiquette(unite, xn + 62, y, 450 - xn - 62);
            y += 32;
        }

        y += 12;
        Button enregistrer = new Button();
        enregistrer.Text = "Enregistrer";
        enregistrer.SetBounds(Px(262), Px(y), Px(90), Px(28));
        enregistrer.Click += delegate { Enregistrer(); DialogResult = DialogResult.OK; };
        Button annuler = new Button();
        annuler.Text = "Annuler";
        annuler.DialogResult = DialogResult.Cancel;
        annuler.SetBounds(Px(358), Px(y), Px(86), Px(28));
        Controls.Add(enregistrer);
        Controls.Add(annuler);
        AcceptButton = enregistrer;
        CancelButton = annuler;
        ClientSize = new Size(Px(460), Px(y + 42));
    }

    void Enregistrer()
    {
        r.Definir("Tib.Intervalle", Tibias.Intervalles[Math.Max(0, intervalle.SelectedIndex)]);
        int d = (int)debut.Value, f = (int)fin.Value;
        if (f <= d) f = Math.Min(24, d + 1);
        r.Definir("Tib.Debut", d);
        r.Definir("Tib.Fin", f);
        string j = "";
        foreach (CheckBox c in jours) j += c.Checked ? "1" : "0";
        r.Definir("Tib.Jours", j);
        r.Definir("Tib.Son", son.SelectedIndex);
        r.Definir("Tib.Volume", volume.Value);
        r.Definir("Tib.Muet", muet.Checked);
        if (premiere.Checked != t.Moitie) r.Definir("Tib.PremiereSemaine", premiere.Checked ? DateTime.Today.ToString("yyyy-MM-dd") : "");
        for (int i = 0; i < t.Exercices.Count; i++)
        {
            Exercice e = t.Exercices[i];
            r.Definir("Tib.Ex" + e.Id + ".Actif", actifs[i].Checked);
            if (series[i] != null) r.Definir("Tib.Ex" + e.Id + ".Series", (int)series[i].Value);
            r.Definir("Tib.Ex" + e.Id + ".Nombre", (int)nombres[i].Value);
        }
        t.Recharger();
    }
}

// ---------- L'application : horloge, agenda, alertes, menu, icône ----------
class Appli : ApplicationContext
{
    const int MinutesEntreMisesAJour = 10, MinutesApresEchec = 2;

    readonly Reglages reglages = Reglages.Charger();
    readonly EtatMusique musique = new EtatMusique();
    readonly EtatAgenda agenda = new EtatAgenda();
    readonly EtatMeteo meteo = new EtatMeteo();
    readonly Minuteur minuteur = new Minuteur();
    readonly Tibias tibias;
    readonly Widget widget;
    readonly NotifyIcon icone = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly System.Windows.Forms.Timer seconde = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer relireMusique = new System.Windows.Forms.Timer();
    readonly float echelle;
    readonly SessionSwitchEventHandler surSession;
    readonly PowerModeChangedEventHandler surAlimentation;

    int tics, restants;
    bool alerteEnCours;
    string cleIcone;

    public Appli()
    {
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) echelle = g.DpiX / 96f;
        agenda.Agendas = Coffre.Charger();
        Lang.Choisir(reglages.Entier("Langue", 0));
        string espece = reglages.Texte("Buddy.Espece", "tamia");
        if (espece == "perso" && Dessin.ChargerPerso()) Dessin.Espece = Dessin.IndexPerso;
        else Dessin.Espece = Math.Max(0, Array.IndexOf(Dessin.Cles, espece));
        tibias = new Tibias(reglages);
        meteo.Ville = reglages.Texte("Meteo.Ville", "");
        meteo.Lat = Reel(reglages.Texte("Meteo.Lat", "0"));
        meteo.Lon = Reel(reglages.Texte("Meteo.Lon", "0"));
        widget = new Widget(echelle, reglages, musique, agenda, tibias, meteo, minuteur);
        IntPtr creerHandle = widget.Handle; // nécessaire pour recevoir les résultats en arrière-plan

        ConstruireMenu();
        widget.ContextMenuStrip = menu;
        widget.CommandeMusique += delegate (Commande c)
        {
            Spotify.Commander(c);
            relireMusique.Stop();
            relireMusique.Start(); // relecture rapide pour suivre le changement
        };
        widget.OuvrirJour += OuvrirGoogleAgenda;
        widget.AjouterAgenda += AjouterAgenda;
        widget.ChoisirVille += ChoisirVille;
        widget.OuvrirReglagesTibias += ReglagesTibias;
        widget.FormClosing += delegate (object o, FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true; // Alt+F4 masque le widget au lieu de tout fermer
            reglages.Definir("Visible", false);
            MajVisibilite();
        };

        tibias.Alerte += SurAlerte;
        tibias.Change += SurChangementTibias;

        icone.ContextMenuStrip = menu;
        icone.Text = "Widget";
        icone.MouseClick += delegate (object o, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            reglages.Definir("Visible", !reglages.Oui("Visible", true));
            MajVisibilite();
        };

        // Verrouillage et veille : les rappels tibias s'arrêtent, et le compteur repart au retour.
        surSession = delegate (object o, SessionSwitchEventArgs e)
        {
            SessionSwitchReason raison = e.Reason;
            Executer(delegate
            {
                if (raison == SessionSwitchReason.SessionLock) tibias.Verrouillage(true);
                else if (raison == SessionSwitchReason.SessionUnlock) tibias.Verrouillage(false);
            });
        };
        surAlimentation = delegate (object o, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Executer(delegate { tibias.Reprise(); });
        };
        try
        {
            SystemEvents.SessionSwitch += surSession;
            SystemEvents.PowerModeChanged += surAlimentation;
        }
        catch { }

        relireMusique.Interval = 350;
        relireMusique.Tick += delegate { relireMusique.Stop(); if (musique.MettreAJour()) widget.Rafraichir(); };

        Tic();
        icone.Visible = true;
        MajVisibilite();
        seconde.Interval = 1000;
        seconde.Tick += delegate { try { Tic(); } catch { } };
        seconde.Start();
    }

    void Executer(MethodInvoker action)
    {
        try { if (widget.IsHandleCreated) widget.BeginInvoke(action); } catch { }
    }

    // ---------- Chaque seconde ----------
    void Tic()
    {
        tics++;
        bool change = musique.MettreAJour();
        if (tics % 5 == 1)
        {
            change |= widget.AppliquerTheme(Theme.Clair() ? Palette.Claire : Palette.Sombre, Theme.Accent());
            widget.Animations = reglages.Oui("Anime", true) && Natif.AnimationsWindows();
        }
        tibias.Tic();
        widget.Annonces();
        PhaseMin debut = minuteur.Tic();
        if (debut != PhaseMin.Arret) FinPhase(debut);
        if (meteo.Configuree && !meteo.Chargement && DateTime.Now >= meteo.Prochaine) ActualiserMeteo();
        if (DateTime.Today != agenda.JourCharge && !agenda.Chargement) agenda.Prochaine = DateTime.MinValue; // minuit
        if (!agenda.Chargement && DateTime.Now >= agenda.Prochaine) ActualiserAgenda();
        if (change || tibias.EnAttente || minuteur.EnCours || tics % 15 == 0) widget.Rafraichir();
        MajIcone();
    }

    // ---------- Alertes tibias ----------
    void SurAlerte()
    {
        if (!alerteEnCours)
        {
            alerteEnCours = true;
            widget.ModuleTemporaire = Module.Tibias;
        }
        if (!widget.Visible && tibias.Courant != null)
            icone.ShowBalloonTip(10000, tibias.Courant.Nom, tibias.Courant.Repetitions(tibias.Moitie) + ". " + tibias.Courant.Consigne, ToolTipIcon.Info);
    }

    void SurChangementTibias()
    {
        // Alerte réglée : le widget revient au module que tu avais choisi.
        if (alerteEnCours && tibias.Vue == VueTibias.Repos)
        {
            alerteEnCours = false;
            widget.ModuleTemporaire = null;
        }
        widget.Rafraichir();
        MajIcone();
    }

    void MajIcone()
    {
        string principal, secondaire;
        widget.Resume(out principal, out secondaire);
        string texte = (principal + " " + secondaire).Trim();
        icone.Text = texte.Length > 63 ? texte.Substring(0, 62) + "…" : texte;
        Color fond = tibias.EnAttente ? Palette.TuileAmbre : Theme.Accent();
        string cle = fond.ToArgb() + "|" + tibias.EnAttente + "|" + Dessin.Espece;
        if (cle == cleIcone) return;
        cleIcone = cle;
        Icon ancienne = icone.Icon;
        icone.Icon = Dessin.Icone(fond, tibias.EnAttente);
        if (ancienne != null) { Natif.DestroyIcon(ancienne.Handle); ancienne.Dispose(); }
    }

    // ---------- Météo et minuteur ----------
    static double Reel(string s)
    {
        double v;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
    }

    void ActualiserMeteo()
    {
        if (meteo.Chargement || !meteo.Configuree) return;
        meteo.Chargement = true;
        int version = meteo.Version;
        string adresse = meteo.Adresse();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string json = null, erreur = null;
            try { json = Telechargement.LireTexte(adresse, 15000); }
            catch (Exception ex) { erreur = Telechargement.DecrireService(ex); }
            Executer(delegate
            {
                if (version != meteo.Version) return; // la ville a changé entre-temps : cette réponse ne la concerne plus
                meteo.Chargement = false;
                if (json != null)
                {
                    try { meteo.Lire(json); meteo.Erreur = null; meteo.Prochaine = DateTime.Now.AddMinutes(30); }
                    catch { erreur = Lang.T("réponse illisible", "unreadable answer", "respuesta ilegible"); }
                }
                if (erreur != null) { meteo.Erreur = erreur; meteo.Prochaine = DateTime.Now.AddMinutes(5); }
                widget.Rafraichir();
            });
        });
    }

    void ChoisirVille()
    {
        Natif.SetForegroundWindow(widget.Handle);
        Lieu lieu;
        using (FenetreVille fenetre = new FenetreVille(echelle, meteo.Ville))
        {
            fenetre.Shown += delegate { fenetre.Activate(); };
            if (fenetre.ShowDialog() != DialogResult.OK || fenetre.Choix == null) return;
            lieu = fenetre.Choix;
        }
        meteo.Choisir(lieu.Nom, lieu.Lat, lieu.Lon);
        reglages.Definir("Meteo.Ville", lieu.Nom);
        reglages.Definir("Meteo.Lat", lieu.Lat.ToString(CultureInfo.InvariantCulture));
        reglages.Definir("Meteo.Lon", lieu.Lon.ToString(CultureInfo.InvariantCulture));
        ActualiserMeteo();
        widget.Rafraichir();
    }

    // Une phase du pomodoro vient de finir : le buddy l'annonce, un son retentit, une bulle prévient si le widget est masqué.
    void FinPhase(PhaseMin phase)
    {
        string texte = phase == PhaseMin.Travail
            ? Lang.T("C'est reparti : ", "Back to work: ", "Manos a la obra: ") + Minuteur.Travail + " min."
            : phase == PhaseMin.Pause
                ? Lang.T("Pause de ", "Break time: ", "Descanso de ") + Minuteur.Courte + " min. " + Lang.T("Lève-toi, étire-toi !", "Stand up and stretch!", "¡Levántate y estírate!")
                : Lang.T("Bravo, quatre séances ! Pause longue de ", "Well done, four sessions! Long break: ", "¡Bien, cuatro sesiones! Descanso largo de ") + Minuteur.Longue + " min.";
        widget.parole.Forcer(texte, 12000);
        if (!reglages.Oui("Min.Muet", false)) Son.Jouer(1, 60);
        if (!widget.Visible) icone.ShowBalloonTip(8000, "Pomodoro", texte, ToolTipIcon.Info);
        widget.Rafraichir();
    }

    // ---------- Agenda ----------
    void ActualiserAgenda()
    {
        if (agenda.Chargement) return;
        if (agenda.Agendas.Count == 0)
        {
            agenda.Prochaine = DateTime.Now.AddMinutes(MinutesEntreMisesAJour);
            agenda.JourCharge = DateTime.Today;
            return;
        }
        agenda.Chargement = true;
        restants = agenda.Agendas.Count;
        List<KeyValuePair<string, DateTime>> jours = EtatAgenda.Jours(DateTime.Now);
        DateTime debut = jours[0].Value, fin = jours[jours.Count - 1].Value.AddDays(1);
        foreach (AgendaSource a in agenda.Agendas)
        {
            AgendaSource source = a;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Evenement> evenements = null;
                string erreur = null;
                try { evenements = Ics.Lire(Telechargement.Lire(source.Adresse), debut, fin, source.Nom, source.Couleur); }
                catch (Exception ex) { erreur = Telechargement.Decrire(ex, source.Adresse); }
                Executer(delegate
                {
                    source.Erreur = erreur;
                    if (evenements != null) source.Evenements = evenements; // en cas d'échec, on garde la dernière version
                    if (--restants > 0) return;
                    agenda.Chargement = false;
                    bool echec = false, reussite = false;
                    foreach (AgendaSource x in agenda.Agendas) { if (x.Erreur != null) echec = true; else reussite = true; }
                    if (reussite) { agenda.MiseAJour = DateTime.Now; agenda.JourCharge = debut; }
                    agenda.Prochaine = DateTime.Now.AddMinutes(echec ? MinutesApresEchec : MinutesEntreMisesAJour);
                    widget.Rafraichir();
                });
            });
        }
    }

    void ActualiserAgendaMaintenant()
    {
        if (agenda.Chargement) return;
        agenda.Prochaine = DateTime.MinValue;
        ActualiserAgenda();
    }

    void AjouterAgenda()
    {
        Natif.SetForegroundWindow(widget.Handle);
        using (FenetreAjout fenetre = new FenetreAjout(echelle, agenda.Agendas.Count))
        {
            fenetre.Shown += delegate { fenetre.Activate(); };
            if (fenetre.ShowDialog() != DialogResult.OK) return;
            AgendaSource a = new AgendaSource();
            a.Nom = fenetre.Nom.Text.Trim();
            a.Adresse = fenetre.Adresse.Text.Trim();
            agenda.Agendas.Add(a);
        }
        SauverAgendas();
        ActualiserAgendaMaintenant();
        widget.Rafraichir();
    }

    void RetirerAgenda(AgendaSource a)
    {
        if (MessageBox.Show(Lang.T("Retirer l'agenda « ", "Remove the calendar \"", "¿Quitar el calendario «") + a.Nom + Lang.T(" » du widget ?", "\" from the widget?", "» del widget?"),
                Lang.T("Agenda", "Calendar", "Calendario"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        agenda.Agendas.Remove(a);
        SauverAgendas();
        widget.Rafraichir();
    }

    void SauverAgendas()
    {
        try { Coffre.Enregistrer(agenda.Agendas); }
        catch (Exception ex) { MessageBox.Show(Lang.T("Les agendas n'ont pas pu être enregistrés :\n", "The calendars could not be saved:\n", "No se pudieron guardar los calendarios:\n") + ex.Message, Lang.T("Agenda", "Calendar", "Calendario")); }
    }

    static void OuvrirGoogleAgenda(DateTime jour)
    {
        try { Process.Start("https://calendar.google.com/calendar/r/day/" + jour.Year + "/" + jour.Month + "/" + jour.Day); } catch { }
    }

    void ReglagesTibias()
    {
        Natif.SetForegroundWindow(widget.Handle);
        using (FenetreReglagesTibias fenetre = new FenetreReglagesTibias(echelle, reglages, tibias))
        {
            fenetre.Shown += delegate { fenetre.Activate(); };
            fenetre.ShowDialog();
        }
        widget.Rafraichir();
    }

    void ChoisirBuddy(int espece)
    {
        reglages.Definir("Buddy.Espece", espece == Dessin.IndexPerso ? "perso" : Dessin.Cles[espece]);
        Dessin.Espece = espece;
        cleIcone = null;
        MajIcone();
        widget.Rafraichir();
    }

    // Choix d'un PNG : il est copié et réduit dans les réglages, puis devient le buddy.
    void ImporterBuddy()
    {
        Natif.SetForegroundWindow(widget.Handle);
        string fichier;
        using (OpenFileDialog dialogue = new OpenFileDialog())
        {
            dialogue.Title = Lang.T("Importer mon buddy", "Import my buddy", "Importar mi buddy");
            dialogue.Filter = Lang.T("Image PNG (*.png)|*.png", "PNG image (*.png)|*.png", "Imagen PNG (*.png)|*.png");
            dialogue.CheckFileExists = true;
            dialogue.Multiselect = false;
            if (dialogue.ShowDialog() != DialogResult.OK) return;
            fichier = dialogue.FileName;
        }
        string erreur = Dessin.ImporterPerso(fichier);
        if (erreur != null)
        {
            MessageBox.Show(Lang.T("Import impossible. ", "Import failed. ", "Importación imposible. ") + erreur, "Tamia", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ChoisirBuddy(Dessin.IndexPerso);
    }

    void SupprimerBuddy()
    {
        bool etaitChoisi = Dessin.Espece == Dessin.IndexPerso;
        Dessin.SupprimerPerso();
        if (etaitChoisi) ChoisirBuddy(0);
        else widget.Rafraichir();
    }

    void ChoisirLangue(int code)
    {
        reglages.Definir("Langue", code);
        Lang.Choisir(code);
        MajIcone();
        widget.Rafraichir();
    }

    void MajVisibilite()
    {
        if (reglages.Oui("Visible", true)) { widget.Show(); widget.Rafraichir(); }
        else widget.Hide();
    }

    // ---------- Menu (clic droit sur le widget ou sur l'icône) ----------
    ToolStripMenuItem Element(string texte, EventHandler clic)
    {
        ToolStripMenuItem mi = new ToolStripMenuItem(texte);
        if (clic != null) mi.Click += clic;
        return mi;
    }

    void ConstruireMenu()
    {
        menu.Opening += delegate (object o, System.ComponentModel.CancelEventArgs e) { MajMenu(); e.Cancel = false; };
        menu.Opened += delegate { widget.MenuOuvert = true; };
        menu.Closed += delegate { widget.MenuOuvert = false; };
        MajMenu();
    }

    // Le menu est reconstruit à chaque ouverture : il reflète l'état du moment.
    void MajMenu()
    {
        menu.Items.Clear();
        // Le tamia annonce les morceaux, les événements proches et le résumé du jour ; l'en-tête garde toujours le morceau.
        ToolStripMenuItem miParle = Element(Lang.T("Le buddy parle", "Buddy talks", "El buddy habla"), delegate { reglages.Definir("Buddy.Muet", !widget.Muet); widget.Annonces(); });
        miParle.Checked = !widget.Muet;
        menu.Items.Add(miParle);
        menu.Items.Add(Element(Lang.T("Que dit le buddy ?", "What does the buddy say?", "¿Qué dice el buddy?"), delegate { widget.Reciter(); }));
        ToolStripMenuItem miBuddy = Element("Buddy", null);
        string[] especes = {
            Lang.T("Tamia", "Chipmunk", "Ardilla listada"), Lang.T("Patate", "Potato", "Patata"), Lang.T("Mésange", "Great tit", "Carbonero común"),
            Lang.T("Campagnol", "Vole", "Topillo"), Lang.T("Alapi", "Antbird", "Hormiguero"), Lang.T("Renard", "Fox", "Zorro"),
            Lang.T("Griffon bruxellois", "Brussels Griffon", "Grifón de Bruselas"), Lang.T("Extraterrestre", "Alien", "Extraterrestre"), Lang.T("Viking", "Viking", "Vikingo") };
        for (int i = 0; i < especes.Length; i++)
        {
            int choix = i;
            ToolStripMenuItem mi = Element(especes[i], delegate { ChoisirBuddy(choix); });
            mi.Checked = Dessin.Espece == i;
            miBuddy.DropDownItems.Add(mi);
        }
        miBuddy.DropDownItems.Add(new ToolStripSeparator());
        if (Dessin.ImagePerso != null)
        {
            ToolStripMenuItem miPerso = Element(Lang.T("Mon buddy", "My buddy", "Mi buddy"), delegate { ChoisirBuddy(Dessin.IndexPerso); });
            miPerso.Checked = Dessin.Espece == Dessin.IndexPerso;
            miBuddy.DropDownItems.Add(miPerso);
        }
        miBuddy.DropDownItems.Add(Element(Lang.T("Importer mon buddy (PNG)…", "Import my buddy (PNG)…", "Importar mi buddy (PNG)…"), delegate { ImporterBuddy(); }));
        if (Dessin.ImagePerso != null)
            miBuddy.DropDownItems.Add(Element(Lang.T("Supprimer mon buddy", "Delete my buddy", "Eliminar mi buddy"), delegate { SupprimerBuddy(); }));
        menu.Items.Add(miBuddy);
        ToolStripMenuItem miDefaut = Element(Lang.T("Module par défaut", "Default module", "Módulo por defecto"), null);
        string[] cles = { "musique", "agenda" }, noms = { Lang.T("Musique", "Music", "Música"), Lang.T("Agenda", "Calendar", "Agenda") };
        string actuel = reglages.Texte("Module.Defaut", "musique");
        for (int i = 0; i < cles.Length; i++)
        {
            string cle = cles[i];
            ToolStripMenuItem mi = Element(noms[i], delegate { reglages.Definir("Module.Defaut", cle); MajIcone(); widget.Rafraichir(); });
            mi.Checked = actuel == cle;
            miDefaut.DropDownItems.Add(mi);
        }
        menu.Items.Add(miDefaut);
        ToolStripMenuItem miLangue = Element(Lang.T("Langue", "Language", "Idioma"), null);
        string[] langues = { "Français", "English", "Español" };
        for (int i = 0; i < langues.Length; i++)
        {
            int code = i;
            ToolStripMenuItem mi = Element(langues[i], delegate { ChoisirLangue(code); });
            mi.Checked = Lang.Code == i;
            miLangue.DropDownItems.Add(mi);
        }
        menu.Items.Add(miLangue);
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem miTibias = Element("Rappels tibias", null);
        if (tibias.ExercicesActifs) miTibias.DropDownItems.Add(Element("Faire un exercice maintenant", delegate { tibias.Declencher(); }));
        if (tibias.EnPause) miTibias.DropDownItems.Add(Element("Reprendre les rappels", delegate { tibias.Reprendre(); }));
        else
        {
            miTibias.DropDownItems.Add(Element("Pause 1 h", delegate { tibias.Pause(DateTime.Now.AddHours(1)); }));
            miTibias.DropDownItems.Add(Element("Pause 2 h", delegate { tibias.Pause(DateTime.Now.AddHours(2)); }));
            miTibias.DropDownItems.Add(Element("Pause jusqu'à demain", delegate { tibias.Pause(DateTime.Today.AddDays(1)); }));
        }
        ToolStripMenuItem miMuet = Element("Son muet", delegate { reglages.Definir("Tib.Muet", !tibias.Muet); });
        miMuet.Checked = tibias.Muet;
        miTibias.DropDownItems.Add(miMuet);
        miTibias.DropDownItems.Add(new ToolStripSeparator());
        miTibias.DropDownItems.Add(Element("Réglages des rappels…", delegate { ReglagesTibias(); }));
        menu.Items.Add(miTibias);

        ToolStripMenuItem miAgenda = Element(Lang.T("Agendas", "Calendars", "Calendarios"), null);
        miAgenda.DropDownItems.Add(Element(Lang.T("Actualiser", "Refresh", "Actualizar"), delegate { ActualiserAgendaMaintenant(); }));
        miAgenda.DropDownItems.Add(Element(Lang.T("Ouvrir Google Agenda", "Open Google Calendar", "Abrir Google Calendar"), delegate { OuvrirGoogleAgenda(DateTime.Today); }));
        miAgenda.DropDownItems.Add(Element(Lang.T("Ajouter un agenda…", "Add a calendar…", "Añadir un calendario…"), delegate { AjouterAgenda(); }));
        ToolStripMenuItem miRetirer = Element(Lang.T("Retirer un agenda", "Remove a calendar", "Quitar un calendario"), null);
        foreach (AgendaSource a in agenda.Agendas)
        {
            AgendaSource source = a;
            miRetirer.DropDownItems.Add(Element(a.Nom, delegate { RetirerAgenda(source); }));
        }
        miRetirer.Enabled = agenda.Agendas.Count > 0;
        miAgenda.DropDownItems.Add(miRetirer);
        menu.Items.Add(miAgenda);

        ToolStripMenuItem miMeteo = Element(Lang.T("Météo", "Weather", "Tiempo"), null);
        if (meteo.Configuree)
        {
            ToolStripMenuItem actuelle = Element(meteo.Ville, null);
            actuelle.Enabled = false;
            miMeteo.DropDownItems.Add(actuelle);
        }
        miMeteo.DropDownItems.Add(Element(Lang.T("Choisir la ville…", "Choose the city…", "Elegir la ciudad…"), delegate { ChoisirVille(); }));
        ToolStripMenuItem miActu = Element(Lang.T("Actualiser", "Refresh", "Actualizar"), delegate { meteo.Prochaine = DateTime.MinValue; });
        miActu.Enabled = meteo.Configuree;
        miMeteo.DropDownItems.Add(miActu);
        ToolStripMenuItem miFond = Element(Lang.T("Météo en fond de bulle", "Weather as bubble background", "Tiempo como fondo de la burbuja"), delegate
        {
            reglages.Definir("Meteo.Fond", !reglages.Oui("Meteo.Fond", true));
            widget.Rafraichir();
        });
        miFond.Checked = reglages.Oui("Meteo.Fond", true);
        miMeteo.DropDownItems.Add(miFond);
        menu.Items.Add(miMeteo);

        ToolStripMenuItem miMin = Element("Pomodoro", null);
        if (!minuteur.Actif) miMin.DropDownItems.Add(Element(Lang.T("Démarrer", "Start", "Iniciar"), delegate { minuteur.Demarrer(); widget.Rafraichir(); }));
        else
        {
            if (minuteur.EnCours) miMin.DropDownItems.Add(Element(Lang.T("Pause", "Pause", "Pausa"), delegate { minuteur.Pause(); widget.Rafraichir(); }));
            else miMin.DropDownItems.Add(Element(Lang.T("Reprendre", "Resume", "Reanudar"), delegate { minuteur.Demarrer(); widget.Rafraichir(); }));
            miMin.DropDownItems.Add(Element(Lang.T("Passer à la phase suivante", "Go to the next phase", "Pasar a la fase siguiente"), delegate { minuteur.Passer(); widget.Rafraichir(); }));
            miMin.DropDownItems.Add(Element(Lang.T("Remettre à zéro", "Reset", "Reiniciar"), delegate { minuteur.Raz(); widget.Rafraichir(); }));
        }
        miMin.DropDownItems.Add(new ToolStripSeparator());
        ToolStripMenuItem miSon = Element(Lang.T("Son de fin de phase", "End-of-phase sound", "Sonido al terminar la fase"), delegate { reglages.Definir("Min.Muet", !reglages.Oui("Min.Muet", false)); });
        miSon.Checked = !reglages.Oui("Min.Muet", false);
        miMin.DropDownItems.Add(miSon);
        menu.Items.Add(miMin);

        ToolStripMenuItem miMusique = Element("Spotify", null);
        miMusique.DropDownItems.Add(Element(Lang.T("Ouvrir Spotify", "Open Spotify", "Abrir Spotify"), delegate { Spotify.Ouvrir(); }));
        ToolStripMenuItem miAnime = Element(Lang.T("Égaliseur animé", "Animated equalizer", "Ecualizador animado"), delegate
        {
            reglages.Definir("Anime", !reglages.Oui("Anime", true));
            widget.Animations = reglages.Oui("Anime", true) && Natif.AnimationsWindows();
        });
        miAnime.Checked = reglages.Oui("Anime", true);
        miMusique.DropDownItems.Add(miAnime);
        menu.Items.Add(miMusique);
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem miCoin = Element(Lang.T("Coin de l'écran", "Screen corner", "Esquina de la pantalla"), null);
        string[,] coins = {
            { "HautGauche", Lang.T("En haut à gauche", "Top left", "Arriba a la izquierda") }, { "HautDroite", Lang.T("En haut à droite", "Top right", "Arriba a la derecha") },
            { "BasGauche", Lang.T("En bas à gauche", "Bottom left", "Abajo a la izquierda") }, { "BasDroite", Lang.T("En bas à droite", "Bottom right", "Abajo a la derecha") }
        };
        string coin = reglages.Texte("Coin", "BasDroite");
        for (int i = 0; i < coins.GetLength(0); i++)
        {
            string valeur = coins[i, 0];
            ToolStripMenuItem mi = Element(coins[i, 1], delegate
            {
                reglages.Definir("Barre", false);
                reglages.Definir("Coin", valeur);
                reglages.Definir("Visible", true);
                MajVisibilite();
            });
            mi.Checked = coin == valeur && !reglages.Oui("Barre", false);
            miCoin.DropDownItems.Add(mi);
        }
        // Dans la barre des tâches : bande compacte au bord gauche (on peut ensuite le glisser le long de la barre).
        ToolStripMenuItem miBarre = Element(Lang.T("Dans la barre des tâches", "In the taskbar", "En la barra de tareas"), delegate
        {
            reglages.Definir("Barre", true);
            reglages.Definir("Coin", "Libre");
            reglages.Definir("X", Screen.PrimaryScreen.Bounds.Left + (int)(120 * echelle));
            reglages.Definir("Visible", true);
            MajVisibilite();
        });
        miBarre.Checked = reglages.Oui("Barre", false);
        miCoin.DropDownItems.Add(new ToolStripSeparator());
        miCoin.DropDownItems.Add(miBarre);
        menu.Items.Add(miCoin);
        ToolStripMenuItem miVoir = Element(Lang.T("Afficher le widget", "Show widget", "Mostrar el widget"), delegate
        {
            reglages.Definir("Visible", !reglages.Oui("Visible", true));
            MajVisibilite();
        });
        miVoir.Checked = reglages.Oui("Visible", true);
        menu.Items.Add(miVoir);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Element(Lang.T("Quitter", "Quit", "Salir"), delegate { Quitter(); }));
    }

    void Quitter()
    {
        seconde.Stop();
        widget.EnregistrerNotes();
        try
        {
            SystemEvents.SessionSwitch -= surSession;
            SystemEvents.PowerModeChanged -= surAlimentation;
        }
        catch { }
        icone.Visible = false;
        icone.Dispose();
        ExitThread();
    }
}