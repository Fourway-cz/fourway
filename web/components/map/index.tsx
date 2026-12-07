"use client";

import dynamic from "next/dynamic";
import type { MapProps } from "./map-view";

const MapView = dynamic(() => import("./map-view"), {
    ssr: false,
    loading: () => <div className="h-full w-full bg-muted animate-pulse" />,
});

export default function Map(props: MapProps) {
    return <MapView {...props} />;
}