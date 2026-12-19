// Optional Cloudflare Worker for real-time shared AAE Skins & Capes
export default {
  async fetch(request) {
    const url = new URL(request.url);
    const repo = "AbdullahAsimErsin/AAE-Launcher";
    if (url.pathname === "/registry.json") {
      return fetch(`https://raw.githubusercontent.com/${repo}/main/cosmetics/registry.json`);
    }
    if (url.pathname.startsWith("/capes/") || url.pathname.startsWith("/skins/")) {
      return fetch(`https://raw.githubusercontent.com/${repo}/main/cosmetics${url.pathname}`);
    }
    return new Response(JSON.stringify({ service: "AAE Cosmetics API", status: "ok" }), {
      headers: { "content-type": "application/json" }
    });
  }
};
