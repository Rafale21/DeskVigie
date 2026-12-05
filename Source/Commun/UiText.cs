using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

internal static class UiText
{
    private sealed class Original { public string Text; }
    private static readonly ConditionalWeakTable<ToolStripItem,Original> originals =
        new ConditionalWeakTable<ToolStripItem,Original>();
    private static int preference, stamp=unchecked(Environment.TickCount-1000);
    public static int Preference { get { Poll();return preference; } }
    internal static int Language
    {
        get
        {
            Poll();
            if(preference!=0)return preference;
            return UiLanguages.Match(CultureInfo.CurrentUICulture.Name);
        }
    }

    private static void Poll()
    {
        int now=Environment.TickCount;
        if(unchecked(now-stamp)<500)return;
        stamp=now;
        preference=WidgetAppearance.Read(WidgetAppearance.SharedKey,"Language",0);
        if(preference<0 || preference>=UiLanguages.Labels.Length)preference=0;
    }

    public static void Set(int choice)
    {
        preference=choice;
        stamp=Environment.TickCount;
        WidgetAppearance.Write(WidgetAppearance.SharedKey,"Language",choice);
    }

    internal static void Reload()
    {
        stamp=unchecked(Environment.TickCount-1000);
        Poll();
    }

    internal static ToolStripMenuItem LanguageMenu(Action refresh)
    {
        var languages=new ToolStripMenuItem("Langue");
        string[] labels=UiLanguages.Labels;
        for(int i=0;i<labels.Length;i++)
        {
            int value=i;
            var option=new ToolStripMenuItem(labels[i]);
            option.Click+=delegate{ UiText.Set(value); refresh(); };
            languages.DropDownItems.Add(option);
        }
        languages.DropDownOpening+=delegate
        {
            for(int i=0;i<labels.Length;i++)
                ((ToolStripMenuItem)languages.DropDownItems[i]).Checked=UiText.Preference==i;
            UiText.Localize(languages.DropDownItems);
        };
        return languages;
    }

    public static string T(string text)
    {
        int lang=Language;
        string[] words;
        if(dictionary.TryGetValue(text,out words))return Word(lang,text,words);
        if(lang==1)return text;
        if(text.EndsWith(" ▾",StringComparison.Ordinal) &&
            dictionary.TryGetValue(text.Substring(0,text.Length-2),out words)) return Word(lang,text.Substring(0,text.Length-2),words)+" ▾";
        int detail=text.IndexOf(" · ",StringComparison.Ordinal);
        if(detail>0 && dictionary.TryGetValue(text.Substring(0,detail),out words)) return Word(lang,text.Substring(0,detail),words)+text.Substring(detail);
        foreach(string prefix in prefixes)
            if(text.StartsWith(prefix,StringComparison.Ordinal) && dictionary.TryGetValue(prefix,out words))
                return Word(lang,prefix,words)+text.Substring(prefix.Length);
        return text;
    }

    private static string Word(int lang,string key,string[] words)
    {
        return lang<=3?words[lang-1]:UiLanguages.Text(lang,(key=="sensor_help"||key=="reset_all_warning"||key=="load_settings_warning")?key:words[1]);
    }

    public static string Display(string text)
    {
        string translated=T(text);
        if(Language==1 || Language==3)return translated;
        string[] from={" o"," Ko"," Mo"," Go"," To"};
        string[] to={" B"," KB"," MB"," GB"," TB"};
        string speed=translated.EndsWith("/s",StringComparison.Ordinal)?"/s":"";
        string main=speed.Length==0?translated:translated.Substring(0,translated.Length-2);
        for(int i=0;i<from.Length;i++)
            if(main.EndsWith(from[i],StringComparison.Ordinal))
                return main.Substring(0,main.Length-from[i].Length)+to[i]+speed;
        return translated;
    }

    private static readonly string[] prefixes={"Batterie ","Page ","Disque ","Auto · ","IP interne : "};

    public static void Localize(ToolStripItemCollection items)
    {
        foreach(ToolStripItem item in items)
        {
            if(item is ToolStripSeparator)continue;
            Original record=originals.GetValue(item,key=>new Original{Text=key.Text});
            string localized=T(record.Text);
            if(item.Text!=localized)item.Text=localized;
            var submenu=item as ToolStripDropDownItem;
            if(submenu!=null && submenu.HasDropDownItems)Localize(submenu.DropDownItems);
        }
    }

    private static readonly Dictionary<string,string[]> dictionary=Build();
    private static Dictionary<string,string[]> Build()
    {
        var map=new Dictionary<string,string[]>(StringComparer.Ordinal);
        string text=@"Quitter|Quitter|Quit|mej
Volume absent|Volume absent|Volume unavailable|ta' tu'lu'be'
Ajouter un widget|Ajouter un widget|Add a widget|jan yIchel
Tous les widgets au premier plan|Tous les widgets au premier plan|All widgets on top|Hoch janmey tlhopDaq
Réseau|Réseau|Network|De'wI' rarwI'
Disques|Disques|Disks|ta'mey
Consommation|Consommation|Power|'ul
Horloge|Horloge|Clock|tlhaq
Image|Image|Image|cha'
Sauvegarder les réglages…|Sauvegarder les réglages…|Save settings…|DuHmey yIpol…
Charger les réglages…|Charger les réglages…|Load settings…|DuHmey yIlaD…
Sauvegarde DeskVigie|Sauvegarde DeskVigie|DeskVigie backup|DeskVigie De'
Sauvegarde de réglages invalide.|Sauvegarde de réglages invalide.|Invalid settings backup.|DuHmey De' lughbe'.
Ferme les widgets avant le chargement.|Ferme les widgets avant le chargement.|Close the widgets before loading.|DuHmey DalaDpa' janmey yISoQmoH.
load_settings_warning|Remplacer les réglages actuels par cette sauvegarde et rouvrir les widgets sauvegardés ?|Replace the current settings with this backup and reopen the saved widgets?|DuHmey ngo' DachoH 'ej janmey DapoSmoHqa''a'?
Aide|Aide|Help|QaH
Guide des widgets|Guide des widgets|Widget guide|janmey ghojmeH paq
Faire un don|Faire un don|Donate|nob yInob
Image et actualisation|Image et actualisation|Images and refresh|cha' chu'qa' je
Récupération et réglages|Récupération et réglages|Recovery and settings|DuHmey chegh je
Fermer|Fermer|Close|SoQmoH
Réinitialiser tous les paramètres…|Réinitialiser tous les paramètres…|Reset all settings…|Hoch DuH yIcheghmoH…
reset_all_warning|Effacer définitivement les paramètres de tous les widgets et de toutes leurs instances, y compris les positions, les liens d’images et la configuration de démarrage ? DeskVigie se fermera après la suppression.|Permanently erase the settings of every widget and instance, including positions, image URLs and startup configuration? DeskVigie will close after removal.|Hoch DuHmey DaQaw'bej'a'? mej DeskVigie.
Taille 1|Taille 1|Size 1|wa' juch
Taille 2|Taille 2|Size 2|cha' juch
Widgets ouverts|Widgets ouverts|Open widgets|janmey chu'lu'bogh
Aucun widget ouvert|Aucun widget ouvert|No open widgets|jan poS tu'lu'be'
Masqué|Masqué|Hidden|So'lu'
Hors écran|Hors écran|Off-screen|jIH HurDaq
Faire clignoter (2 s)|Faire clignoter (2 s)|Flash (2 s)|wovmoH (2 lup)
Ramener sur l’écran principal|Ramener sur l’écran principal|Bring to primary display|jIH wa'DIchDaq yIqeng
Réinitialiser la position|Réinitialiser la position|Reset position|Daq yIcheghmoH
Réinitialiser les paramètres…|Réinitialiser les paramètres…|Reset settings…|DuHmey yIcheghmoH…
Rétablir les réglages de ce widget ?|Rétablir les réglages de ce widget ?|Restore this widget’s default settings?|janvam DuHmey DacheghmoH'a'?
IMAGE|IMAGE|IMAGE|cha'
Configurer le lien de l’image|Configurer le lien de l’image|Set the image URL|cha' rarwI' yIwIv
Lien direct de l’image…|Lien direct de l’image…|Direct image URL…|cha' rarwI'…
Taille originale|Taille originale|Original size|cha' juch motlh
Ouvrir le dossier des widgets|Ouvrir le dossier des widgets|Open widgets folder|janmey nagh yIpoSmoH
Largeur de l’image|Largeur de l’image|Image width|cha' juch
Actualiser l’image|Actualiser l’image|Refresh image|cha' yIchu'qa'
Actualisation automatique…|Actualisation automatique…|Automatic refresh…|cha' chu'qa'lu'…
Actualisation de l’image…|Actualisation de l’image…|Refreshing image…|cha' chu'qa'lu'…
Impossible d’actualiser l’image.|Impossible d’actualiser l’image.|Could not refresh the image.|cha' chu'qa'laHbe'.
Adresse HTTP ou HTTPS|Adresse HTTP ou HTTPS|HTTP or HTTPS address|HTTP pagh HTTPS rarwI'
Saisis un lien HTTP ou HTTPS valide.|Saisis un lien HTTP ou HTTPS valide.|Enter a valid HTTP or HTTPS URL.|HTTP pagh HTTPS rarwI' lugh yIghItlh.
Par intervalle|Par intervalle|At regular intervals|poH pIm
À partir d’une heure précise|À partir d’une heure précise|From a set time|poH le'vo'
Intervalle|Intervalle|Interval|poH
Secondes|Secondes|Seconds|lupmey
Minutes|Minutes|Minutes|tupmey
Heures|Heures|Hours|rep
Annuler|Annuler|Cancel|qIl
Thème|Thème|Theme|yugh
HORLOGE|HORLOGE|CLOCK|tlhaq
Semaine|Semaine|Week|Hogh
Afficher les widgets|Afficher les widgets|Show widgets|janmey yI'ang
Masquer les widgets|Masquer les widgets|Hide widgets|janmey yISo'
Afficher l’icône|Afficher l’icône|Show tray icon|Degh yI'ang
Masquer l’icône|Masquer l’icône|Hide tray icon|Degh yISo'
Relancer les widgets en administrateur|Relancer les widgets en administrateur|Restart widgets as administrator|vu'wI' DaDI' janmey yItaghqa'
Ouvre ce lanceur avec les mêmes droits que DeskVigie.|Ouvre ce lanceur avec les mêmes droits que DeskVigie.|Open this launcher with the same permissions as DeskVigie.|DeskVigie chaw'mey rurmoH.
Transparent|Transparent|Transparent|leghlaHlu'
Toujours au premier plan|Toujours au premier plan|Always on top|reH tlhopDaq
Aimantation aux bords|Aimantation aux bords|Snap to edges|veH rarlu'
Désactivé|Désactivé|Disabled|chu'lu'be'
Mode normal|Mode normal|Normal mode|motlh
Mode administrateur|Mode administrateur|Administrator mode|vu'wI'
Certains widgets n’ont pas pu s’ouvrir.|Certains widgets n’ont pas pu s’ouvrir.|Some widgets could not open.|poSlaHbe' 'op janmey.
Démarrer avec Windows|Démarrer avec Windows|Start with Windows|tagh Windows taghDI'
Synchroniser les thèmes|Synchroniser les thèmes|Sync themes|yugh yIrurmoH
Couleur de Windows|Couleur de Windows|Windows accent color|Windows rItlh
Teinter le fond sombre|Teinter le fond sombre|Tint dark background|HurghwI' yIrItlh
Langue|Langue|Language|Hol
Aide capteurs|Aide capteurs|Sensor help|noch QaH
Automatique|Automatique|Automatic|ra'lu'be'DI'
Orange|Orange|Orange|Doq 'ej SuD
Bleu|Bleu|Blue|SuD
Vert|Vert|Green|SuD
Violet|Violet|Purple|Doq 'ej Hurgh
Rouge|Rouge|Red|Doq
Noir|Noir|Black|qIj
Gris foncé|Gris foncé|Dark gray|chIS 'ej Hurgh
Gris|Gris|Gray|chIS 'ej qIj
Blanc|Blanc|White|chIS
Afficher toutes les courbes CPU|Afficher toutes les courbes CPU|Show all CPU traces|CPU Hoch yI'ang
Capteurs : détails|Capteurs : détails|Sensor details|noch De'
Aucun ventilateur CPU détecté|Aucun ventilateur CPU détecté|No CPU fan found|CPU SuSmoHwI' tu'lu'be'
Aucune température CPU détectée|Aucune température CPU détectée|No CPU temperature found|CPU tujHat tu'lu'be'
Aucun capteur de température CPU trouvé.|Aucun capteur de température CPU trouvé.|No CPU temperature sensor found.|CPU tujHat noch tu'lu'be'.
Interface réseau…|Interface réseau…|Network adapter…|De'wI' tlham…
Répartir les threads sur plusieurs pages|Répartir les threads sur plusieurs pages|Paginate threads|CPU mIwmey navmeyDaq yIwav
Afficher les lignes des threads|Afficher les lignes des threads|Show thread rows|CPU mIwmey tetlh yI'ang
Afficher le graphique|Afficher le graphique|Show chart|cha' yI'ang
Équipement absent|Équipement absent|Device absent|jan tu'lu'be'
Durée du graphique…|Durée du graphique…|Chart duration…|cha' poH…
Réception (DL)|Réception (DL)|Receive (DL)|Hev (DL)
Envoi (UP)|Envoi (UP)|Send (UP)|ngeH (UP)
Toutes les interfaces|Toutes les interfaces|All adapters|Hoch rarwI'
 (hors ligne)| (hors ligne)| (offline)| (Qapbe')
Auto · |Auto · |Auto · |ra'lu'be'DI' · 
Auto · Hors ligne|Auto · Hors ligne|Auto · Offline|Qapbe'
Interface absente|Interface absente|Adapter absent|rarwI' tu'lu'be'
↓ Réception|↓ Réception|↓ Receive|↓ Hev
Émission ↑|Émission ↑|Send ↑|ngeH ↑
IP int.|IP int.|LAN IP|qoD IP
IP ext.|IP ext.|Public IP|Hur IP
Recherche…|Recherche…|Looking up…|nej…
Actualiser l’IP externe|Actualiser l’IP externe|Refresh public IP|Hur IP yInej
IP externe indisponible|IP externe indisponible|Public IP unavailable|Hur IP tu'lu'be'
Ouvrir le Moniteur de ressources|Ouvrir le Moniteur de ressources|Open Resource Monitor|naQ leghwI' yIpoSmoH
IP interne : |IP interne : |Local IP: |qoD IP: 
DISQ|DISQ|DISK|ta'
DISQUES|DISQUES|DISKS|ta'mey
Tous ▾|Tous ▾|All ▾|Hoch ▾
Tous les volumes|Tous les volumes|All volumes|Hoch ta'mey
Aucun volume|Aucun volume|No volumes|ta' tu'lu'be'
Volumes affichés|Volumes affichés|Visible volumes|ta'mey 'anglu'bogh
Volumes masqués|Volumes masqués|Volumes hidden|ta'mey So'lu'
Activité 0–100 %|Activité 0–100 %|Activity 0–100%|vang 0–100%
Carte graphique|Carte graphique|Graphics card|GPU
Charge|Charge|Load|vang
Partagée|Partagée|Shared|lo'lu'bogh
Température|Température|Temperature|tujHat
Ventilateur|Ventilateur|Fan|SuSmoHwI'
Temp. — ▾|Temp. — ▾|Temp. — ▾|tuj — ▾
Vent. — ▾|Vent. — ▾|Fan — ▾|SuS — ▾
Vent. —|Vent. —|Fan —|SuS —
Aucun GPU|Aucun GPU|No GPU|GPU tu'lu'be'
GPU absent|GPU absent|GPU absent|GPU tu'lu'be'
Capteurs : activer HWiNFO ou Libre Hardware Monitor|Capteurs : activer HWiNFO ou Libre Hardware Monitor|Enable HWiNFO or Libre Hardware Monitor sensors|HWiNFO pagh Libre Hardware Monitor yIlo'
CONSO|CONSO|POWER|'ul
Total ▾|Total ▾|Total ▾|Hoch ▾
Total estimé|Total estimé|Estimated total|Hoch noHlu'bogh
Total mesuré|Total mesuré|Measured total|Hoch juvlu'bogh
Total|Total|Total|Hoch
Équipement affiché|Équipement affiché|Displayed device|jan 'anglu'bogh
Équipement absent ▾|Équipement absent ▾|Device absent ▾|jan tu'lu'be' ▾
Estimé|Estimé|Estimated|noHlu'
Capteur|Capteur|Sensor|noch
Mesure en cours…|Mesure en cours…|Measuring…|juv…
Carte mère, RAM, ventilateurs|Carte mère, RAM, ventilateurs|Board, RAM, fans|RAM, SuSmoHwI'
Batterie |Batterie |Battery |'ul ngaSwI' 
Disque |Disque |Disk |ta' 
Page |Page |Page |nav 
Mesure…|Mesure…|Measuring…|juv…
Au repos|Au repos|Idle|leS
Indisponible|Indisponible|Unavailable|tu'lu'be'
Aucune VRAM|Aucune VRAM|No VRAM|VRAM tu'lu'be'
Admin requis|Admin requis|Admin needed|vu'wI' poQ
ETW indisponible|ETW indisponible|ETW unavailable|ETW tu'lu'be'
Initialisation…|Initialisation…|Starting…|tagh…
Réinitialiser les maxima|Réinitialiser les maxima|Reset peaks|QatlhwI' yIteq
Réinitialisé|Réinitialisé|Reset|teqlu'
Recherche de l’IP externe…|Recherche de l’IP externe…|Looking up public IP…|Hur IP nej…
Actualisation échouée. Cliquer pour réessayer.|Actualisation échouée. Cliquer pour réessayer.|Refresh failed. Click to retry.|luj. yInIDqa'
Lancer les Top en administrateur pour mesurer les débits par processus.|Lancer les Top en administrateur pour mesurer les débits par processus.|Run Top as administrator for per-process rates.|TOP vu'wI' rurmoH.

Aucun ventilateur identifié comme CPU. Si le capteur a un nom générique, renomme-le CPU Fan dans le logiciel de capteurs.|Aucun ventilateur identifié comme CPU. Si le capteur a un nom générique, renomme-le CPU Fan dans le logiciel de capteurs.|No CPU fan identified. Rename a generic reading CPU Fan in the sensor tool.|CPU SuSmoHwI' tu'lu'be'. CPU Fan pong yIlo'.
sensor_help|CPU, GPU : dans HWiNFO, activer Enable reporting to Gadget puis Report value in Gadget pour chaque capteur voulu. Libre Hardware Monitor : activer le serveur Web local 127.0.0.1:8085. Disques : Windows ou un outil de capteurs doit fournir leur température. Conso : Total mesuré exige un capteur de puissance d’entrée ; ≈ signale une estimation. Top NET peut nécessiter un lancement en administrateur.|CPU and GPU: in HWiNFO, enable gadget reporting and select Report value in Gadget for each sensor. In Libre Hardware Monitor, enable the local web server at 127.0.0.1:8085. Disks need temperatures from Windows or a sensor tool. Measured total power needs an input power sensor; ≈ means estimated. Top NET may require administrator rights.|CPU GPU je: HWiNFO boq noch yIchu'. Libre Hardware Monitor: 127.0.0.1:8085 yIchu'. ta' tujHat Windows noch je yIlo'. 'ul ≈ noHlu'. NET TOP vu'wI' nIS.";
        foreach(string line in text.Split('\n'))
        {
            string[] parts=line.TrimEnd('\r').Split('|');
            if(parts.Length==4)map.Add(parts[0],new[]{parts[1],parts[2],parts[3]});
        }
        return map;
    }
}
