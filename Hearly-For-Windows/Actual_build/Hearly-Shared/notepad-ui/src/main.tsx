import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import "./design/notepad.css";
import { PreviewApp } from "./preview/PreviewApp";

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <PreviewApp />
  </StrictMode>,
);
