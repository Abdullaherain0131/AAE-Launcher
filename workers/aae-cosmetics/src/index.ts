import { env } from "cloudflare:workers";

const MAX_PNG_BYTES = 512 * 1024; // 512 KB cap for skins and capes
const USERNAME_RE = /^[a-zA-Z0-9_]{3,16}$/;
const PNG_MAGIC = new Uint8Array([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);

interface PlayerProfile {
	username: string;
	model: "slim" | "classic";
	hasSkin: boolean;
	hasCape: boolean;
	updatedAt: string;
}

const CORS_HEADERS: Record<string, string> = {
	"Access-Control-Allow-Origin": "*",
	"Access-Control-Allow-Methods": "GET, POST, PUT, OPTIONS",
	"Access-Control-Allow-Headers": "Content-Type, X-Skin-Model",
};

function jsonResponse(data: unknown, status = 200, cacheSec = 0): Response {
	return new Response(JSON.stringify(data), {
		status,
		headers: {
			...CORS_HEADERS,
			"Content-Type": "application/json; charset=utf-8",
			"Cache-Control": cacheSec > 0 ? `public, max-age=${cacheSec}` : "no-store",
		},
	});
}

function isPng(bytes: Uint8Array): boolean {
	if (bytes.byteLength < PNG_MAGIC.length) return false;
	for (let i = 0; i < PNG_MAGIC.length; i++) {
		if (bytes[i] !== PNG_MAGIC[i]) return false;
	}
	return true;
}

async function readBoundedPng(request: Request): Promise<Uint8Array | Response> {
	const cl = request.headers.get("content-length");
	if (cl && Number(cl) > MAX_PNG_BYTES) {
		return jsonResponse({ ok: false, error: "PNG exceeds 512 KB limit" }, 413);
	}
	const reader = request.body?.getReader();
	if (!reader) {
		return jsonResponse({ ok: false, error: "Empty request body" }, 400);
	}
	const chunks: Uint8Array[] = [];
	let total = 0;
	while (true) {
		const { done, value } = await reader.read();
		if (done) break;
		if (!value) continue;
		total += value.byteLength;
		if (total > MAX_PNG_BYTES) {
			await reader.cancel();
			return jsonResponse({ ok: false, error: "PNG exceeds 512 KB limit" }, 413);
		}
		chunks.push(value);
	}
	if (total < PNG_MAGIC.length) {
		return jsonResponse({ ok: false, error: "Invalid PNG payload" }, 400);
	}
	const combined = new Uint8Array(total);
	let offset = 0;
	for (const chunk of chunks) {
		combined.set(chunk, offset);
		offset += chunk.byteLength;
	}
	if (!isPng(combined)) {
		return jsonResponse({ ok: false, error: "File must be a valid PNG image" }, 415);
	}
	return combined;
}

async function registerPlayerInIndex(kv: KVNamespace, usernameLower: string): Promise<void> {
	const raw = await kv.get("index:players");
	let list: string[] = [];
	if (raw) {
		try {
			const parsed = JSON.parse(raw);
			if (Array.isArray(parsed)) list = parsed.filter((v): v is string => typeof v === "string");
		} catch {
			list = [];
		}
	}
	if (!list.includes(usernameLower)) {
		list.push(usernameLower);
		if (list.length > 1000) list = list.slice(list.length - 1000);
		await kv.put("index:players", JSON.stringify(list));
	}
}

export default {
	async fetch(request: Request): Promise<Response> {
		if (request.method === "OPTIONS") {
			return new Response(null, { status: 204, headers: CORS_HEADERS });
		}

		const url = new URL(request.url);
		const path = url.pathname;
		const origin = url.origin;
		const kv = env.AAE_COSMETICS_KV;

		// 1. Health check
		if (request.method === "GET" && (path === "/" || path === "/health")) {
			return jsonResponse({
				ok: true,
				service: "aae-cosmetics",
				version: "1.0.0",
				author: "Abdullah Asim Ersin",
				endpoints: {
					health: `${origin}/health`,
					registry: `${origin}/registry.json`,
					defaultCape: `${origin}/assets/cape/default.png`,
					player: `${origin}/player/{username}`,
					uploadSkin: `${origin}/player/{username}/skin`,
					uploadCape: `${origin}/player/{username}/cape`,
				},
			});
		}

		// 2. Global registry of synced AAE players + default AAE cape
		if (request.method === "GET" && path === "/registry.json") {
			const rawIndex = await kv.get("index:players");
			let players: string[] = [];
			if (rawIndex) {
				try {
					const parsed = JSON.parse(rawIndex);
					if (Array.isArray(parsed)) players = parsed.filter((v): v is string => typeof v === "string");
				} catch {
					players = [];
				}
			}
			const hasDefaultCape = (await kv.get("cape:default", "arrayBuffer")) !== null;
			return jsonResponse(
				{
					service: "aae-cosmetics",
					defaultCapeUrl: hasDefaultCape ? `${origin}/assets/cape/default.png` : null,
					playerCount: players.length,
					players,
				},
				200,
				30,
			);
		}

		// 3. Download raw PNG assets (/assets/skin/:user.png or /assets/cape/:user.png)
		const assetMatch = path.match(/^\/assets\/(skin|cape)\/([a-zA-Z0-9_]{3,16})\.png$/);
		if (request.method === "GET" && assetMatch) {
			const kind = assetMatch[1];
			const userLower = assetMatch[2].toLowerCase();
			let data = await kv.get(`${kind}:${userLower}`, "arrayBuffer");
			if (!data && kind === "cape") {
				data = await kv.get("cape:default", "arrayBuffer");
			}
			if (!data) {
				return jsonResponse({ ok: false, error: "Asset not found" }, 404);
			}
			return new Response(data, {
				status: 200,
				headers: {
					...CORS_HEADERS,
					"Content-Type": "image/png",
					"Cache-Control": "public, max-age=300",
				},
			});
		}

		// 4. Player metadata lookup (/player/:username)
		const playerMatch = path.match(/^\/player\/([a-zA-Z0-9_]{3,16})$/);
		if (request.method === "GET" && playerMatch) {
			const userLower = playerMatch[1].toLowerCase();
			const raw = await kv.get(`profile:${userLower}`);
			if (!raw) {
				return jsonResponse({
					ok: true,
					registered: false,
					username: playerMatch[1],
					skinUrl: null,
					capeUrl: `${origin}/assets/cape/default.png`,
					model: "slim",
				}, 200, 30);
			}
			const profile = JSON.parse(raw) as PlayerProfile;
			return jsonResponse(
				{
					ok: true,
					registered: true,
					username: profile.username,
					model: profile.model,
					skinUrl: profile.hasSkin ? `${origin}/assets/skin/${userLower}.png` : null,
					capeUrl: profile.hasCape
						? `${origin}/assets/cape/${userLower}.png`
						: `${origin}/assets/cape/default.png`,
					updatedAt: profile.updatedAt,
				},
				200,
				30,
			);
		}

		// 5. Upload skin or cape (/player/:username/skin or /player/:username/cape)
		const uploadMatch = path.match(/^\/player\/([a-zA-Z0-9_]{3,16})\/(skin|cape)$/);
		if ((request.method === "POST" || request.method === "PUT") && uploadMatch) {
			const username = uploadMatch[1];
			const kind = uploadMatch[2];
			if (!USERNAME_RE.test(username)) {
				return jsonResponse({ ok: false, error: "Invalid username (3-16 chars: A-Z, 0-9, _)" }, 400);
			}
			const parsed = await readBoundedPng(request);
			if (parsed instanceof Response) return parsed;

			const userLower = username.toLowerCase();
			const existingRaw = await kv.get(`profile:${userLower}`);
			let profile: PlayerProfile = {
				username,
				model: "slim",
				hasSkin: false,
				hasCape: false,
				updatedAt: new Date().toISOString(),
			};
			if (existingRaw) {
				try {
					profile = { ...profile, ...(JSON.parse(existingRaw) as Partial<PlayerProfile>) };
				} catch {
					// keep default profile
				}
			}

			if (kind === "skin") {
				const hdrModel = (request.headers.get("x-skin-model") ?? "").toLowerCase();
				if (hdrModel === "slim" || hdrModel === "classic") {
					profile.model = hdrModel;
				}
				profile.hasSkin = true;
			} else {
				profile.hasCape = true;
			}
			profile.username = username;
			profile.updatedAt = new Date().toISOString();

			await kv.put(`${kind}:${userLower}`, parsed);
			await kv.put(`profile:${userLower}`, JSON.stringify(profile));
			await registerPlayerInIndex(kv, userLower);

			console.log(
				JSON.stringify({
					event: "cosmetic_uploaded",
					kind,
					username: userLower,
					bytes: parsed.byteLength,
					model: profile.model,
				}),
			);

			return jsonResponse({
				ok: true,
				username: profile.username,
				kind,
				bytes: parsed.byteLength,
				model: profile.model,
				url: `${origin}/assets/${kind}/${userLower}.png`,
				profileUrl: `${origin}/player/${userLower}`,
			});
		}

		return jsonResponse({ ok: false, error: "Not found" }, 404);
	},
} satisfies ExportedHandler;
