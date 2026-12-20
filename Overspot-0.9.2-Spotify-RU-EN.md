# Overspot 0.9.2 · Spotify

[Русский](#ru) · [English](#en)

<a id="ru"></a>

## Русский

**Вход нужен только для избранного и плейлистов.** Для управления воспроизведением, перемотки, громкости и оформления достаточно настольного Spotify и медиасессии Windows. При первом запуске используется English (US). Раскройте островок, нажмите полузакрашенный круг и выберите один из пяти флагов в строке Language / Язык. Доступны English (US), Русский, Español, Français и Italiano. Выбор сохраняется автоматически.

### Подключение для личного проекта

1. Нажмите правой кнопкой на островке или значке в трее и выберите **Подключить Spotify Web API…**. Также можно нажать **+** во время воспроизведения. В этом случае после успешного входа Overspot попытается сохранить выбранный трек.
2. Нажмите **Открыть Spotify Dashboard** или перейдите в [панель разработчика](https://developer.spotify.com/dashboard). Войдите с тем же аккаунтом, что и в настольном Spotify. Владельцу приложения Personal нужен Spotify Premium.
3. Для своего личного проекта нажмите **Create app**. Подойдёт имя «My desktop player» и описание «Private desktop overlay for saving songs». Если предлагается выбор API, отметьте **Web API**. Если приложение уже создано, откройте его настройки.
4. Нажмите **Копировать** в Overspot и добавьте в **Redirect URIs** точное значение `http://127.0.0.1:43821/callback`. Используйте числовой адрес и сохраните путь без завершающего слеша. Если есть кнопка **Add**, нажмите её. Ознакомьтесь с условиями Spotify, примите их, если согласны, и нажмите **Save**.
5. В обзоре приложения скопируйте **Client ID**. Вставьте его в одноимённое поле Overspot и нажмите **Войти через Spotify**. Оставьте окно открытым. В системном браузере проверьте аккаунт и разрешите доступ к текущей песне, библиотеке и плейлистам. Пароль вводится только на сайте Spotify.
6. Вернитесь в Overspot. После проверки аккаунта окно закроется. Успешное подключение можно проверить через меню в трее по пункту **Spotify подключён · Отключить аккаунт**. Для смены аккаунта выберите этот пункт и повторите подключение. Для отзыва доступа на стороне Spotify используйте [страницу приложений](https://www.spotify.com/account/apps/).

### Сохранение песни

- **+** справа от следующего трека добавляет песню в «Любимые треки» и открывает меню после подтверждения Spotify. Зелёная галочка открывает меню повторно. Правая кнопка на плюсе открывает его без автоматического сохранения.
- Нажмите значок справа от названия плейлиста. Изменения отображаются после подтверждения Spotify. Галочка означает, что песня уже есть в списке. Видимые строки проверяются по мере прокрутки. **Готово** закрывает меню.
- В меню нажмите плюс для добавления или зелёную галочку для удаления. Избранное и каждый плейлист меняются независимо. «Готово» закрывает меню.

### Если что-то не работает

- При ошибке Redirect URI сравните адрес посимвольно и проверьте Client ID. Если порт 43821 занят, закройте использующую его программу и повторите вход.
- Если доступ запрещён, проверьте права в Dashboard и аккаунт в браузере. Убедитесь, что композиция играет на этом компьютере. При несовпадении названия или исполнителя сохранение останавливается. Подкасты и локальные файлы не поддерживаются.
- Изменения из другого клиента обычно проверяются раз в 25 секунд, пока островок виден и есть текущая песня. Тусклый значок после ошибки означает, что статус не удалось обновить. При ограничении запросов дождитесь разрешённого Spotify времени повтора. Для длинных плейлистов проверка может занять время.
- При истечении или отзыве разрешения подключитесь снова. Для обычного использования вводить токены вручную не требуется.

### Авторизация и публикация

| Параметр | Зачем он нужен |
|---|---|
| Client ID | Идентификатор приложения в Spotify. Сам по себе не даёт доступа к аккаунту. |
| Client Secret | Секрет для конфиденциальных клиентов. Overspot использует PKCE и не требует этот секрет. |
| Access Token | Краткосрочное разрешение выполнять запросы от имени пользователя. Хранится в памяти. |
| Refresh Token | Позволяет получить новый Access Token. Хранится с Client ID в защищённом Windows DPAPI файле `%LOCALAPPDATA%\Overspot\spotify.dat` для текущего пользователя. |

Для GitHub используйте чистые архивы релиза. Не публикуйте файлы из профиля Windows, токены и секреты. В поставке нет общего Client ID и вашего аккаунта.

Для личного некоммерческого проекта владелец Premium может создать собственное приложение Personal. У одного приложения разрешён владелец и до пяти других пользователей из User Management. Эти пользователи авторизуются каждый под своим аккаунтом. Personal не даёт разрешения на массовую интеграцию. Ввод индивидуальных Client ID не заменяет одобрение Spotify. Для продукта с общедоступной интеграцией нужен Business, зарегистрированная организация, проверка и согласование со Spotify. Бесплатное размещение на GitHub само по себе этого не меняет.

<a id="en"></a>

## English

**Sign-in is optional.** Playback, seeking, volume and appearance use the desktop player and Windows. English (US) is the default. Expand the island, click the half-filled circle and select a flag under Language. The options are English (US), Russian, Spanish, French and Italian.

### Connect a personal project

1. Right-click the island or tray icon and select **Connect Spotify Web API…**. You can also click **+** during playback. This asks Overspot to save that song once sign-in succeeds.
2. Select **Open Spotify Dashboard** or open the [Developer Dashboard](https://developer.spotify.com/dashboard). Sign in with the same account as the desktop player. The owner of a Personal app needs Spotify Premium.
3. For your own personal project select **Create app**. You can use “My desktop player” as the name and “Private desktop overlay for saving songs” as the description. Choose **Web API** if prompted. For an existing app, open its settings.
4. Select **Copy** in Overspot and add `http://127.0.0.1:43821/callback` under **Redirect URIs**. Use the numeric address with no trailing slash. Click **Add** if shown. Review the terms, accept them if you agree and select **Save**.
5. Copy the **Client ID** from the app overview, paste it into Overspot and select **Sign in with Spotify**. Leave the dialog open. Check the account in your browser and grant access to the current track, library and playlists. Only enter your password on Spotify’s website.
6. Return to Overspot. The dialog closes after account verification. Look for **Spotify connected · Disconnect account** in the tray menu. To switch accounts, select that command and reconnect. To revoke access on Spotify, visit [Manage apps](https://www.spotify.com/account/apps/).

### Save a song

- Click **+** to the right of Next. Spotify confirms the save to Liked Songs, then the playlist menu opens. Click the green check to reopen it. Right-click **+** to open the menu without liking the track.
- Click the icon on the right of each playlist. A change appears once Spotify confirms it. A check means the song is already present. Visible rows are checked as you scroll. Click **Done** to close.
- Click a check mark once to remove the song from that list or Liked Songs. Other playlists are unaffected.

### Troubleshooting

Check the exact Redirect URI and Client ID if sign-in fails. Port 43821 must be free. For access errors check the Dashboard permissions and the account in your browser. Play a Spotify track on this computer. Mismatched metadata, episodes and local files cannot be saved.

Overspot normally checks for external changes every 25 seconds while visible with a current song. A dimmed status after an error means the last check failed. Wait for Spotify’s retry interval if you hit a limit. Large playlists may take time to check. Reconnect if authorization expires or is revoked.

### Credentials and distribution

| Item | Purpose |
|---|---|
| Client ID | Identifies the developer app. It does not grant account access on its own. |
| Client Secret | A credential for confidential clients. Overspot uses PKCE and does not need this secret. |
| Access Token | Short-lived API permission for the signed-in user. Kept in memory. |
| Refresh Token | Obtains a new access token. Stored with the Client ID under Windows DPAPI for the current user in `%LOCALAPPDATA%\Overspot\spotify.dat`. |

Use clean release archives for GitHub. Keep profile files, tokens and secrets private. No shared Client ID or personal account is bundled.

For a private, non-commercial project a Premium owner can register a Personal app. One app supports the owner and up to five additional users added through User Management. Each user signs in individually. Personal access does not authorize a public integration. Asking users to enter separate IDs does not replace Spotify approval. To offer a public integration, Business access requires a registered business, verification and approval. Free GitHub distribution does not automatically qualify.

### Spotify for Developers

[Access tiers](https://developer.spotify.com/personal/documentation/web-api/concepts/access-tiers) · [Apps](https://developer.spotify.com/personal/documentation/web-api/concepts/apps) · [Redirect URIs](https://developer.spotify.com/personal/documentation/web-api/concepts/redirect_uri) · [PKCE](https://developer.spotify.com/documentation/web-api/tutorials/code-pkce-flow) · [Playlists](https://developer.spotify.com/personal/documentation/web-api/concepts/playlists) · [Developer Terms](https://developer.spotify.com/terms)
