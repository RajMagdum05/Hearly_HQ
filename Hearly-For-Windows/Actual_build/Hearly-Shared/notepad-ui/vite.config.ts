import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

// base "./" so the built files load from file:// or a WebView2 virtual host later.
export default defineConfig({
  base: "./",
  plugins: [react()],
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./test/setup.ts"],
  },
});
