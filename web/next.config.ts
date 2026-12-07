import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  /* config options here */
  async rewrites() {
    return [
      {
        source: "/api/:path*",
        destination: `${process.env.FOURWAY_API_URL ?? "http://localhost:8080"}/:path*`,
      },
    ];
  },
  experimental: {
    agentFeedback: true,
  },
  cacheComponents: true,
  partialPrefetching: true,
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
  allowedDevOrigins: ["10.10.60.250", "10.0.1.20"],
  redirects() {
    return [
      {
        source: '/instagram',
        destination: 'https://www.instagram.com/fourway.cz/',
        permanent: false,
      },
      {
        source: '/tiktok',
        destination: 'https://www.tiktok.com/@fourway.cz',
        permanent: false,
      },
      {
        source: '/threads',
        destination: 'https://www.threads.com/@fourway.cz',
        permanent: false,
      },
      {
        source: '/discord',
        destination: 'https://discord.gg/nXpMSWUJPC',
        permanent: false,
      },
    ]
  },
};

export default nextConfig;
