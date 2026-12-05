using System.Drawing;
using System.Windows.Forms;

internal static class WidgetHelp
{
    internal static void Show(IWin32Window owner,bool sensors)
    {
        bool french=UiText.Language==1;
        using(var form=new Form
        {
            Text=UiText.T("Aide")+" · DeskVigie",
            ClientSize=new Size(650,430),
            MinimumSize=new Size(560,340),
            StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
            Font=SystemFonts.MessageBoxFont,
            ShowInTaskbar=owner==null,
            MinimizeBox=false
        })
        {
            var tabs=new TabControl{Dock=DockStyle.Fill};
            AddPage(tabs,"Guide des widgets",french?GettingStartedFr:GettingStartedEn);
            AddPage(tabs,"Aide capteurs",french?SensorsFr:UiText.T("sensor_help")+"\r\n\r\n"+SensorsEn);
            AddPage(tabs,"Image et actualisation",french?ImagesFr:ImagesEn);
            TabPage recovery=AddPage(tabs,"Récupération et réglages",french?RecoveryFr:RecoveryEn);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,MinimumSize=new Size(0,40)};
            var save=new Button{Text=UiText.T("Sauvegarder les réglages…"),AutoSize=true};
            var load=new Button{Text=UiText.T("Charger les réglages…"),AutoSize=true};
            save.Click+=delegate
            {
                if(WidgetHub.Current!=null)WidgetHub.Current.ExportSettings(form);
            };
            load.Click+=delegate
            {
                if(WidgetHub.Current!=null&&WidgetHub.Current.RequestSettingsImport(form))form.Close();
            };
            var reset=new Button{Text=UiText.T("Réinitialiser tous les paramètres…"),AutoSize=true};
            reset.Click+=delegate
            {
                if(WidgetHub.Current!=null&&WidgetHub.Current.RequestResetAllSettings(form))form.Close();
            };
            actions.Controls.Add(save);
            actions.Controls.Add(load);
            actions.Controls.Add(reset);
            recovery.Controls.Add(actions);
            actions.BringToFront();
            tabs.SelectedIndex=sensors?1:0;
            form.Controls.Add(tabs);
            var row=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=38,FlowDirection=FlowDirection.RightToLeft};
            var close=new Button{Text=UiText.T("Fermer"),DialogResult=DialogResult.Cancel,Width=95,Height=26};
            row.Controls.Add(close);
            form.Controls.Add(row);
            form.CancelButton=close;
            if(owner==null)form.ShowDialog();
            else form.ShowDialog(owner);
        }
    }

    private static TabPage AddPage(TabControl tabs,string title,string text)
    {
        var page=new TabPage(UiText.T(title)){Padding=new Padding(8)};
        page.Controls.Add(new TextBox
        {
            Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
            BackColor=SystemColors.Window,Text=text.Replace("\r\n","\n").Replace("\n","\r\n")
        });
        tabs.TabPages.Add(page);
        return page;
    }

    private const string GettingStartedFr=@"Ouvrir et déplacer les widgets

Lancer-Tous.cmd ouvre les widgets principaux et les TOP instantanés. Les lanceurs dans chaque sous-dossier ouvrent un widget à la fois. Relance le même fichier pour ajouter une autre instance. Le menu Ajouter un widget de l’icône ouvre les mêmes widgets et classements.

Tous les widgets au premier plan active ou désactive le premier plan pour les fenêtres ouvertes. Le menu Widgets ouverts permet aussi de régler une seule instance.

Glisse un widget pour le déplacer. Un clic simple active le bouton sous le pointeur. Le clic droit donne accès au thème, au premier plan, à l’aimantation et aux options du widget. Sur CPU, NET, Disques, GPU et Conso, tu peux masquer le graphique en gardant les mesures instantanées.

Les deux IP du widget Réseau sont cliquables. L’IP interne ouvre le Moniteur de ressources, et l’IP externe ouvre la fiche publique de l’adresse. Le bouton à côté de l’IP externe la réactualise.

Dans un TOP Max, ↻ remet les pics à zéro. Un clic sur un processus ouvre le Gestionnaire des tâches et tente de sélectionner sa ligne.";
    private const string GettingStartedEn=@"Opening and moving widgets

Lancer-Tous.cmd opens the main widgets and live rankings. The launchers in each folder open one widget at a time. Run the same launcher again to add another instance. The tray’s Add a widget menu opens the same widgets and rankings.

All widgets on top toggles always-on-top for open windows. In Open widgets you can also change it for a single instance.

Drag a widget to move it. Click to activate the control under the pointer. Right-click for themes, always-on-top, snapping, and widget options. CPU, NET, Disks, GPU, and Power can hide their chart while keeping live readings.

The local NET address opens Resource Monitor. The public address opens its public information page. The button next to it refreshes the public address.

In a Max ranking, ↻ clears the peaks. Clicking a process opens Task Manager and attempts to select its row.";

    private const string SensorsFr=@"Températures, ventilation et fréquence

Dans HWiNFO, ouvre les paramètres des capteurs et l’onglet Windows Gadget. Active Enable reporting to Gadget, puis Report value in Gadget pour chacun des capteurs à publier. Laisse HWiNFO ouvert pendant les relevés.

Dans Libre Hardware Monitor, lance le serveur Web local sur 127.0.0.1:8085. Le widget récupère les capteurs qu’il y trouve.

Clique sur la température ou les tr/min pour choisir une sonde. Sur GPU, sélectionne d’abord la carte en haut du widget. Un tiret indique qu’aucune valeur n’a été reçue. Sur un portable hybride, une sonde peut cesser de répondre pendant la veille du GPU dédié.

Disques, puissance et classements

Windows ou un outil de capteurs doit fournir la température des disques. Pour Conso, ≈ indique une estimation. Un total mesuré exige un capteur de puissance d’entrée. La puissance de recharge apparaît quand le matériel communique cette mesure pendant la charge.

Pour un TOP NET ou Disques qui affiche Admin requis, clique sur le message et valide la demande Windows. Tu peux aussi choisir le mode administrateur dans Démarrer avec Windows si ton compte le permet.";
    private const string SensorsEn=@"Sensor selection and missing values

Choose the graphics card before picking its sensors. Click the temperature or fan speed to select a reading. A dash means no reading has been received. A laptop’s dedicated GPU may stop reporting sensors while asleep.

The ≈ symbol indicates estimated power. Battery charging power is shown when the hardware supplies that measurement. If the NET or Disk rankings show Admin needed, click the message and approve the Windows prompt.";

    private const string ImagesFr=@"Ajouter une image

Lance Image/Lancer-Gadget-Image.cmd. Par clic droit, renseigne le lien HTTP ou HTTPS direct du fichier, puis règle Taille 1 et Taille 2 indépendamment. Un clic sur l’image passe d’une vue à l’autre. Chacune garde sa position. Taille originale suit la résolution reçue dans la limite de l’espace à l’écran.

Actualisation automatique

L’image se charge dès l’ouverture. Choisis ensuite un intervalle simple ou une heure de référence et un intervalle. Avec une référence à 16 h 02 et un intervalle d’une heure, une ouverture à 16 h 30 charge l’image aussitôt, puis la prochaine actualisation planifiée a lieu à 17 h 02.

Le menu Actualiser l’image lance un téléchargement manuel. Si une actualisation échoue, la dernière image reçue reste affichée.";
    private const string ImagesEn=@"Adding an image

Open Image/Lancer-Gadget-Image.cmd. Right-click to enter the direct HTTP or HTTPS image URL and configure Size 1 and Size 2 independently. Click the image to switch views. Each view retains its own position. Original size follows the received resolution, within the available screen space.

Automatic refresh

The image loads at launch. Pick a regular interval or an anchor time plus an interval. With a 16:02 anchor and a one-hour interval, opening at 16:30 loads the image immediately and schedules the next refresh for 17:02.

Refresh image downloads it manually. If an update fails, the last successful image stays visible.";

    private const string RecoveryFr=@"Retrouver un widget

Dans le menu de l’icône, ouvre Widgets ouverts et sélectionne l’instance. Fais-la clignoter, ramène-la sur l’écran principal ou rétablis sa position. Tu peux aussi réinitialiser ses réglages seuls pour garder l’emplacement. Si l’icône est masquée, lance Afficher-Icone.cmd depuis le dossier de la suite.

Démarrage et sauvegarde

Démarrer avec Windows restaure les widgets mémorisés après la connexion. Le mode administrateur nécessite un compte autorisé et une validation à l’activation. Après une mise à jour, sélectionne à nouveau ce mode pour actualiser la copie utilisée au démarrage.

Sauvegarder les réglages crée un fichier qui contient tes positions, tes choix et tes liens d’images. Charger les réglages remplace la configuration des widgets après confirmation et rouvre les widgets de la sauvegarde. Le mode de démarrage Windows reste défini sur chaque PC.

Les réglages sont dans le Registre de ton compte sous HKEY_CURRENT_USER\Software. Le bouton Réinitialiser tous les paramètres de cet onglet efface ceux de toute la suite et désactive son lancement automatique, après confirmation.";
    private const string RecoveryEn=@"Recovering a widget

Open the tray menu and choose Open widgets. From the instance’s menu, flash it, bring it to the primary display, or reset its position. Reset settings is separate and keeps the position. If the tray icon is hidden, run Afficher-Icone.cmd from the suite folder.

Startup and settings

Start with Windows restores your saved widgets after sign-in. Administrator mode requires an authorized account and confirmation when enabled. After upgrading, select it again to refresh the startup copy.

Save settings creates a file containing positions, preferences and image URLs. Load settings replaces the widget configuration after confirmation and reopens the backed-up widgets. The Windows startup mode remains local to each PC.

Settings are stored in your account’s registry under HKEY_CURRENT_USER\Software. Reset all settings removes this suite’s settings and turns off its automatic launch after confirmation.";
}
