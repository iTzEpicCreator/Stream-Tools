# Chat Dock

**What it is:** streamers need to read chat while they're live. The usual way is each platform's pop-out chat in a browser window, or a multi-platform chat widget open in a browser, which means switching away from OBS.

**What this version adds:** OBS can show web pages as docks, panels inside the OBS window. This is a small helper for that.

`chat-dock.html` puts any chat widget in an OBS dock. You can then read chat from every platform inside OBS, next to your scenes, without a browser window open.

It's a frame with a dark background. You give it the widget's address and it shows that page.

## Install
1. Get the address of the chat widget you want. Two that read chat from Streamer.bot:
   - [ChatRD](https://github.com/vortisrd/chatrd): `https://vortisrd.github.io/chatrd/chat.html?streamerBotServerPort=8090&showTwitch=true&showYoutube=true&showKick=true`
   - [nutty.gg multichat](https://nutty.gg/): build your link on their site, with address `127.0.0.1` and port `8090`.
2. Encode it so it can go inside another address: paste it into any "URL encode" tool, or in a browser console run `encodeURIComponent('<widget address>')`.
3. In OBS: **Docks > Custom Browser Docks**. Name it `Chat` and set the URL to:
   `file:///C:/path/to/chat-dock.html?url=<encoded widget address>`
4. Click **Apply** and drag the dock where you want it.

Both example widgets need the Streamer.bot WebSocket server on, port `8090` ([Before you start](../README.md#before-you-start)).

## Simpler option
Most widgets work as a dock on their own: paste the widget address straight into **Custom Browser Docks**. Use `chat-dock.html` when you want the dark background behind a transparent widget, or one file to point every dock at.

## Troubleshooting
- **Empty dark dock:** the `?url=` part is missing or wasn't encoded.
- **Widget shows but no messages:** the widget can't reach Streamer.bot. Check the WebSocket server is running and the port in the widget address matches.
