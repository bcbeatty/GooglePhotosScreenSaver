/*
 * Settings to fill in before packaging the app (they can also be changed on the TV, in Settings).
 *
 * clientId: the "Application (client) ID" of your app registration in Microsoft Entra. See tv/webos/README.md
 *           for the one-time setup. Typing it here saves typing a long ID with the TV remote.
 * tenant:   "common" (personal and work/school accounts), "consumers" (personal only), "organizations",
 *           or a tenant ID. Must match how the app registration was set up.
 */
window.PHOTO_TV_CONFIG = {
  clientId: "166f9dfe-f3ad-4c38-8087-67832359f02d",
  tenant: "common",
};
