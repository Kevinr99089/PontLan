# PontLAN

**A temporary, code-protected network drive between two Windows PCs on the same local network.**

One PC shares a folder or a whole drive and shows a temporary code. The other PC types that code, and a new network drive (e.g. `Z:`) appears in File Explorer. Copy, move and open files as if they were local. When the transfer is over, everything PontLAN created is removed.

No installation, no account, no cloud, no third-party server: a single ~120 KB `.exe` that uses the file sharing (SMB) already built into Windows.

> 🇫🇷 **Version française plus bas** : [aller à la version française](#-version-française)

> ⚠️ **Status: beta.** PontLAN works, but it has not yet been tested on many different PCs, networks and Wi-Fi cards. Please report any problem in the Issues tab.

> 🏷️ **Working title.** "PontLAN" is a temporary name for now and may change in a future version.

---

## Features

- **Server / receiver in one app**: choose the role when you start it.
- **Temporary 12-character code** (e.g. `K7F2-9QXM-4HTR`). It changes every 5 minutes while nobody is connected and stops working as soon as someone connects.
- **One connection only**: once the receiver is connected, nobody else can join.
- **Real network drive in File Explorer**, named `PontLAN (address)`.
- **No time limit**: the connection lasts until someone presses **End transfer**, or one of the PCs shuts down.
- **Encrypted traffic** (SMB 3 encryption is forced).
- **Read-only option**: the receiver can copy but cannot move or delete.
- **Administrator access from the receiver**: for folders protected on the server (other user profiles, system folders…), type an administrator account of the server **on the receiver**: right-click the folder → *Show more options* → **Open with administrator access (PontLAN)**, or use the button in the app.
- **Direct Wi-Fi (automatic)**: the server creates its own Wi-Fi hotspot so the two PCs talk directly, without the router. The receiver tries **6 GHz** first, falls back to **5 GHz**, joins on its own, and goes back to your usual Wi-Fi at the end.
- **Optional SMB compression**: faster for documents and other compressible files (useless for photos, videos and archives).
- **English / French interface**, switchable at any time from a drop-down menu.
- **Automatic cleanup**: temporary account, shares, firewall rule, permissions and hotspot settings are removed or restored at the end, and again on the next start if the app was closed abruptly.

## Why PontLAN?

- **Nothing to install, nothing to set up**: one portable `.exe`, which can even run from a USB stick. No IP settings, no Windows sharing options to configure, no accounts to create by hand.
- **No internet needed**: with a direct cable or PontLAN's direct Wi-Fi, two PCs can exchange files with no router and no internet connection.
- **No size limit, no upload**: files go straight from one PC to the other. For large files, it is much faster than sending them through a cloud service.
- **Private**: files never leave your local network and never go through a third-party server.
- **A real drive, not just a transfer**: open a document, watch a video or run a portable program directly from the other PC, without copying it first. Any software (backup tools, `robocopy`, photo managers…) can use the drive like a local one.
- **Both directions**: the receiver can also put files on the server (unless *Read-only* is ticked).
- **No trace left behind**: unlike a Windows share that stays open because someone forgot it, everything is removed at the end.
- **Administrator access from a distance**: open protected folders of the server without walking over to it.
- **Free, open source, in English and French.**

## Use cases

- **Moving to a new PC**: get documents, pictures and desktop files from the old PC straight into the new one.
- **IT repair and maintenance**: save a customer's data before reinstalling Windows, then leave without leaving anything behind on their PC.
- **Large files**: videos, ISO images, virtual machine disks, game folders, backups.
- **The forgotten file**: grab a file that is on the other PC in the house in a few seconds.
- **Helping family or friends** without leaving a permanent share open on their PC.
- **Protected folders**: recover files from another user's profile or a system folder of the server, with the server's administrator password typed on the receiver.
- **Offline transfers**: no internet, or no router at all, using a direct cable or direct Wi-Fi.
- **Working on files remotely**: edit a document or play a media file that is on the other PC, without copying it first.

## Requirements

- **Windows 11** (Windows 10 should work but is not the main target).
- .NET Framework 4.8, **already included in Windows 10 and 11**: nothing to install.
- Both PCs on the **same local network** (router, direct Ethernet cable, or PontLAN's direct Wi-Fi).
- On the server: **administrator rights** (one UAC prompt at start-up).
- For the direct Wi-Fi: a Wi-Fi card that supports Windows' mobile hotspot on the server, and an internet connection on the server (a Windows requirement to turn the hotspot on; the transfer itself does not go through the internet). 6 GHz requires **Wi-Fi 6E** cards on **both** PCs.

## Download

Download `PontLAN.exe` from the [Releases](../../releases) page and copy it to **both** PCs. Both PCs must run the **same version**.

The executable is not code-signed, so Windows SmartScreen may show *"Windows protected your PC"* the first time. Click **More info** → **Run anyway**.

The `PontLAN.exe` file in Releases is **built automatically by GitHub Actions** from the `PontLAN.cs` source code of this repository: what you download is exactly what you can read here.

## How to use

### On the PC that has the files (server)

1. Run `PontLAN.exe` → **Share this PC (server)** → accept the UAC prompt.
2. **Browse…** to pick a folder or a drive. Tick **Read-only** and/or **Compression** if needed.
3. Click **Start sharing**. The window shows:
   - the **addresses** of this PC, each labelled (*via router*, *direct cable*, *hotspot*);
   - the **temporary code**.

### On the other PC (receiver)

1. Run `PontLAN.exe` → **Connect to a PC (receiver)**.
2. Type one of the server's **addresses** and the **code**, then **Connect**.
3. The drive opens in File Explorer. Work normally, **keep the PontLAN window open**.
4. Press **End transfer** when you are done. The drive disappears and the server cleans everything up.

### Administrator access

If File Explorer says *"You do not have permission"* on a folder of the server:

- right-click the folder → *Show more options* → **Open with administrator access (PontLAN)**, or
- click **Administrator access…** in the receiver window, or
- tick **Connect as administrator of the server** before connecting.

Type an administrator account **of the server** (name, or e-mail for a Microsoft account) and its **password** (not the PIN). The receiver then has full administrator rights over the server's files until the end of the transfer. After 3 wrong passwords, the server stops sharing.

### Direct Wi-Fi

Once connected through the router, click **Switch to direct Wi-Fi (automatic)** on the receiver. Everything else is automatic. On Windows 11 24H2 and later, scanning for Wi-Fi networks requires **Settings → Privacy & security → Location → Let desktop apps access your location**; PontLAN tells you if it is blocked.

The server can also turn the hotspot on by hand (**Create direct Wi-Fi**, with a 5 GHz / 6 GHz choice) and shows its name and password.

## Expected speeds

PontLAN adds no slowdown of its own: speed depends on the link between the two PCs.

| Link | Typical real speed |
|---|---|
| Wi-Fi 5, both PCs through the router | 20–35 MB/s |
| Direct Wi-Fi 6 (5 GHz) | 70–100 MB/s |
| Direct Wi-Fi 6E (6 GHz) | up to ~150 MB/s, depending on the driver |
| Gigabit Ethernet cable | ~110 MB/s |
| 2.5 Gb Ethernet | ~280 MB/s |

Thousands of small files are always much slower than a few large ones. For those, `robocopy` with `/MT:16` copies several files at once.

## Security

How it works:

- A **hidden temporary local account** (`PontLAN`) is created on the server; its password is the temporary code.
- The folder is shared through a **hidden, temporary SMB share** (gone after a reboot) with **forced encryption** and a **limit of one connection**.
- A **temporary firewall rule** only allows PCs from the **local subnet** on port 445.
- Once the receiver is connected, the code is replaced by a random 44-character secret that nobody knows.
- For administrator access, the server checks the password itself, and the Windows setting that allows administrator rights over the network (`LocalAccountTokenFilterPolicy`) is only enabled for **a few seconds**, during the reconnection, then restored.

Known limits, honestly:

- **Local network only**: PontLAN is not designed to work over the internet.
- In administrator mode, the receiver has **full administrator rights** over the server's files, not only the shared folder. End the transfer as soon as you are done.
- The code protects the encryption key. At 12 characters (~60 bits) an offline attack is impractical, but PontLAN has **not been audited** by a third party.
- If the network drops during a transfer, the drive does not reconnect by itself (the code is single-use): start sharing again to get a new code.

## Troubleshooting

| Message | What to do |
|---|---|
| Wrong code | The code changes every 5 minutes: check the server screen. |
| Server not found | Check the address and that both PCs are on the same network. |
| Someone is already connected | Only one receiver at a time: end the other transfer first. |
| This PC already has another connection to that server | Run `net use * /delete` in a terminal, then retry. |
| Windows blocks the Wi-Fi scan | Allow desktop apps to access your location (see *Direct Wi-Fi*). |

Every error shows a Windows error number. Please include it, and a screenshot of both windows, when you open an issue.

## License

PontLAN is released under the **MIT License**: you can use, copy, modify and share it freely, as long as the copyright notice is kept. It is provided "as is", without any warranty. See [LICENSE](LICENSE).

*AI-assisted (Claude).*

---

## 🇫🇷 Version française

**Un lecteur réseau temporaire, protégé par un code, entre deux PC Windows du même réseau local.**

Un PC partage un dossier ou un disque entier et affiche un code temporaire. L'autre PC saisit ce code, et un nouveau lecteur réseau (par exemple `Z:`) apparaît dans l'Explorateur de fichiers. Vous copiez, déplacez et ouvrez les fichiers comme s'ils étaient sur votre PC. À la fin du transfert, tout ce que PontLAN a créé est supprimé.

Sans installation, sans compte, sans cloud ni serveur extérieur : un seul `.exe` d'environ 120 Ko, qui utilise le partage de fichiers (SMB) déjà présent dans Windows.

> ⚠️ **État : bêta.** PontLAN fonctionne, mais n'a pas encore été testé sur beaucoup de PC, de réseaux et de cartes Wi-Fi différents. Signalez tout problème dans l'onglet Issues.

> 🏷️ **Nom provisoire.** « PontLAN » est un nom temporaire pour le moment, qui pourra changer dans une prochaine version.

### Fonctionnalités

- **Serveur ou receveur dans la même application** : vous choisissez le rôle au lancement.
- **Code temporaire de 12 caractères**, renouvelé toutes les 5 minutes tant que personne n'est connecté, et inutilisable dès qu'une connexion est établie.
- **Une seule connexion** : une fois le receveur connecté, personne d'autre ne peut entrer.
- **Un vrai lecteur réseau dans l'Explorateur**, nommé `PontLAN (adresse)`.
- **Pas de limite de temps** : la connexion dure jusqu'à **Terminer le transfert**, ou jusqu'à l'arrêt d'un des deux PC.
- **Échanges chiffrés** (chiffrement SMB 3 imposé).
- **Option lecture seule** : le receveur peut copier, mais ni déplacer ni supprimer.
- **Accès administrateur depuis le receveur** : pour un dossier protégé sur le serveur, saisissez un compte administrateur du serveur **sur le receveur** : clic droit sur le dossier → *Afficher plus d'options* → **Ouvrir avec l'accès administrateur (PontLAN)**, ou le bouton de l'application.
- **Wi-Fi direct (automatique)** : le serveur crée son propre point d'accès, et les deux PC communiquent sans passer par la box. Le receveur essaie le **6 GHz**, se rabat sur le **5 GHz**, s'y connecte tout seul et revient sur votre Wi-Fi habituel à la fin.
- **Compression SMB en option** : plus rapide pour les documents (inutile pour les photos, vidéos et archives).
- **Interface en français ou en anglais**, modifiable à tout moment dans un menu déroulant.
- **Nettoyage automatique** : compte temporaire, partages, règle du pare-feu, droits et réglages du point d'accès sont supprimés ou restaurés à la fin, et de nouveau au lancement suivant si l'application a été fermée brutalement.

### Pourquoi PontLAN ?

- **Rien à installer ni à configurer** : un seul `.exe` portable, qui peut même se lancer depuis une clé USB. Pas d'adresse IP à régler, pas d'options de partage Windows à fouiller, pas de compte à créer à la main.
- **Pas besoin d'internet** : avec un câble direct ou le Wi-Fi direct de PontLAN, deux PC échangent des fichiers sans box et sans connexion internet.
- **Pas de limite de taille, pas d'envoi en ligne** : les fichiers vont directement d'un PC à l'autre. Pour de gros fichiers, c'est bien plus rapide qu'un service cloud.
- **Confidentiel** : les fichiers ne quittent jamais votre réseau local et ne passent par aucun serveur extérieur.
- **Un vrai lecteur, pas un simple envoi** : vous ouvrez un document, regardez une vidéo ou lancez un programme portable directement depuis l'autre PC, sans copie préalable. N'importe quel logiciel (sauvegarde, `robocopy`, gestionnaire de photos…) peut utiliser le lecteur comme un disque local.
- **Dans les deux sens** : le receveur peut aussi déposer des fichiers sur le serveur (sauf en *Lecture seule*).
- **Aucune trace** : contrairement à un partage Windows oublié qui reste ouvert, tout est supprimé à la fin.
- **Accès administrateur à distance** : ouvrir les dossiers protégés du serveur sans vous déplacer jusqu'à lui.
- **Gratuit, open source, en français et en anglais.**

### Cas d'usage

- **Passage à un nouveau PC** : récupérer documents, images et Bureau de l'ancien PC directement sur le nouveau.
- **Dépannage et maintenance informatique** : sauvegarder les données d'un client avant de réinstaller Windows, puis repartir sans rien laisser sur son PC.
- **Gros fichiers** : vidéos, images ISO, disques de machines virtuelles, dossiers de jeux, sauvegardes.
- **Le fichier oublié** : récupérer en quelques secondes un fichier resté sur l'autre PC de la maison.
- **Dépanner un proche** sans laisser de partage ouvert en permanence sur son PC.
- **Dossiers protégés** : récupérer les fichiers du profil d'un autre utilisateur ou d'un dossier système du serveur, avec le mot de passe administrateur du serveur saisi sur le receveur.
- **Transferts hors ligne** : sans internet, voire sans box, grâce au câble direct ou au Wi-Fi direct.
- **Travailler à distance sur des fichiers** : modifier un document ou lire un fichier multimédia resté sur l'autre PC, sans le copier.

### Prérequis

- **Windows 11** (Windows 10 devrait fonctionner, mais n'est pas la cible principale).
- .NET Framework 4.8, **déjà inclus dans Windows 10 et 11** : rien à installer.
- Les deux PC sur le **même réseau local** : box, câble Ethernet direct ou Wi-Fi direct de PontLAN.
- Sur le serveur : **droits administrateur** (une demande UAC au lancement).
- Pour le Wi-Fi direct : une carte Wi-Fi compatible avec le point d'accès mobile de Windows sur le serveur, et une connexion internet sur le serveur. Windows l'exige pour activer le point d'accès, mais le transfert ne passe pas par internet. Le 6 GHz demande des cartes **Wi-Fi 6E** sur **les deux** PC.

### Téléchargement

Téléchargez `PontLAN.exe` depuis la page [Releases](../../releases) et copiez-le sur **les deux** PC, dans la **même version**.

L'exécutable n'est pas signé : au premier lancement, SmartScreen peut afficher *« Windows a protégé votre ordinateur »*. Cliquez sur **Informations complémentaires** → **Exécuter quand même**.

Le fichier `PontLAN.exe` des Releases est **compilé automatiquement par GitHub Actions** à partir du code source `PontLAN.cs` de ce dépôt : ce que vous téléchargez correspond exactement à ce que vous pouvez lire ici.

### Utilisation

**Sur le PC qui a les fichiers (serveur)**

1. Lancez `PontLAN.exe` → **Partager ce PC (serveur)** → acceptez la demande UAC.
2. **Parcourir…** pour choisir un dossier ou un disque. Cochez **Lecture seule** et/ou **Compression** si besoin.
3. Cliquez sur **Démarrer le partage**. La fenêtre affiche les **adresses** du PC, chacune avec son type (*via la box*, *câble direct*, *point d'accès*), et le **code temporaire**.

**Sur l'autre PC (receveur)**

1. Lancez `PontLAN.exe` → **Se connecter à un PC (receveur)**.
2. Saisissez une **adresse** du serveur et le **code**, puis **Se connecter**.
3. Le lecteur s'ouvre dans l'Explorateur. Travaillez normalement en **laissant la fenêtre PontLAN ouverte**.
4. Cliquez sur **Terminer le transfert** une fois fini : le lecteur disparaît et le serveur nettoie tout.

**Accès administrateur** : si l'Explorateur affiche *« Vous n'avez pas l'autorisation »*, faites un clic droit sur le dossier → *Afficher plus d'options* → **Ouvrir avec l'accès administrateur (PontLAN)**. Vous pouvez aussi utiliser **Accès administrateur…**, ou cocher **Se connecter en administrateur du serveur** avant la connexion. Saisissez un compte administrateur **du serveur** et son **mot de passe** (pas le code PIN). Le receveur a alors tous les droits administrateur sur les fichiers du serveur jusqu'à la fin du transfert. Après 3 mauvais mots de passe, le serveur arrête le partage.

**Wi-Fi direct** : une fois connecté via la box, cliquez sur **Passer en Wi-Fi direct (automatique)** sur le receveur, et tout le reste se fait seul. Sous Windows 11 24H2 et suivants, la recherche de réseaux Wi-Fi demande d'activer **Paramètres → Confidentialité et sécurité → Localisation → Autoriser les applications de bureau à accéder à votre localisation**. PontLAN vous prévient si c'est bloqué.

Le serveur peut aussi activer le point d'accès à la main (**Créer un Wi-Fi direct**, avec le choix 5 GHz / 6 GHz) et affiche son nom et son mot de passe.

### Vitesses attendues

PontLAN ne ralentit rien par lui-même : la vitesse dépend de la liaison entre les deux PC.

| Liaison | Vitesse réelle habituelle |
|---|---|
| Wi-Fi 5, les deux PC via la box | 20 à 35 Mo/s |
| Wi-Fi 6 direct (5 GHz) | 70 à 100 Mo/s |
| Wi-Fi 6E direct (6 GHz) | jusqu'à ~150 Mo/s, selon le pilote |
| Câble Ethernet Gigabit | ~110 Mo/s |
| Ethernet 2,5 Gb | ~280 Mo/s |

Des milliers de petits fichiers vont toujours beaucoup moins vite que quelques gros. Dans ce cas, `robocopy` avec `/MT:16` copie plusieurs fichiers à la fois.

### Sécurité

Fonctionnement :

- Un **compte local temporaire et caché** (`PontLAN`) est créé sur le serveur ; son mot de passe est le code temporaire.
- Le dossier est partagé par un **partage SMB caché et temporaire** (il disparaît au redémarrage), avec **chiffrement imposé** et **une seule connexion autorisée**.
- Une **règle de pare-feu temporaire** n'autorise que les PC du **réseau local** sur le port 445.
- Dès que le receveur est connecté, le code est remplacé par un secret aléatoire de 44 caractères que personne ne connaît.
- Pour l'accès administrateur, le serveur vérifie lui-même le mot de passe, et le réglage Windows qui autorise les droits administrateur par le réseau (`LocalAccountTokenFilterPolicy`) n'est activé que **quelques secondes**, le temps de la reconnexion, puis restauré.

Limites connues, en toute transparence :

- **Réseau local uniquement** : PontLAN n'est pas conçu pour fonctionner par internet.
- En mode administrateur, le receveur a **tous les droits administrateur** sur les fichiers du serveur, pas seulement sur le dossier partagé. Terminez le transfert dès que vous avez fini.
- Le code protège la clé de chiffrement. Avec 12 caractères (~60 bits), une attaque hors ligne n'est pas réaliste, mais PontLAN **n'a pas été audité** par un tiers.
- Si le réseau coupe pendant un transfert, le lecteur ne se reconnecte pas tout seul (le code est à usage unique) : relancez le partage pour obtenir un nouveau code.

### Dépannage

| Message | Que faire |
|---|---|
| Code incorrect | Le code change toutes les 5 minutes : regardez l'écran du serveur. |
| Serveur introuvable | Vérifiez l'adresse et que les deux PC sont sur le même réseau. |
| Quelqu'un est déjà connecté | Un seul receveur à la fois : terminez d'abord l'autre transfert. |
| Ce PC a déjà une autre connexion vers ce serveur | Lancez `net use * /delete` dans un terminal, puis réessayez. |
| Windows bloque la recherche Wi-Fi | Autorisez les applications de bureau à accéder à la localisation (voir *Wi-Fi direct*). |

Chaque erreur affiche un numéro d'erreur Windows. Indiquez-le, avec une capture des deux fenêtres, quand vous ouvrez une issue.

### Licence

PontLAN est distribué sous **licence MIT** : vous pouvez l'utiliser, le copier, le modifier et le partager librement, à condition de conserver la mention de copyright. Il est fourni « tel quel », sans aucune garantie. Voir [LICENSE](LICENSE).

*Assisté par IA (Claude).*
