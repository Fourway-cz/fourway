"use client";

import { useEffect, useRef } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";

const apiKey = process.env.NEXT_PUBLIC_CARTO_API_KEY;

export interface MapMarker {
    id: string | number;
    position: [number, number];
    label?: string;
}

export interface MapProps {
    center?: [number, number];
    zoom?: number;
    interactive?: boolean;
    showLabels?: boolean;
    markers?: MapMarker[];
    route?: [number, number][];
    className?: string;
}

export default function MapView({
                                    center = [50.0755, 14.4378],
                                    zoom = 13,
                                    interactive = true,
                                    showLabels = true,
                                    markers = [],
                                    route,
                                    className = "h-full w-full",
                                }: MapProps) {
    const containerRef = useRef<HTMLDivElement>(null);
    const mapRef = useRef<L.Map | null>(null);
    const tileLayerRef = useRef<L.TileLayer | null>(null);
    const layersRef = useRef<L.LayerGroup | null>(null);
    const mapStyle = showLabels ? "light_all" : "light_nolabels";

    useEffect(() => {
        const container = containerRef.current;
        if (!container) return;

        const map = L.map(container, {
            zoomControl: interactive,
            scrollWheelZoom: interactive,
            dragging: interactive,
            doubleClickZoom: interactive,
            touchZoom: interactive,
            attributionControl: interactive,
        }).setView([50.0755, 14.4378], 13);

        mapRef.current = map;
        map.createPane("markers-pane").style.zIndex = "450";
        tileLayerRef.current = L.tileLayer(
            `https://basemaps.cartocdn.com/light_all/{z}/{x}/{y}{r}.png?key=${apiKey}`,
            {
                attribution:
                    '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> &copy; <a href="https://carto.com/attributions">CARTO</a>',
            },
        ).addTo(map);
        layersRef.current = L.layerGroup().addTo(map);

        return () => {
            map.remove();
            mapRef.current = null;
            tileLayerRef.current = null;
            layersRef.current = null;
        };
    }, [interactive]);

    useEffect(() => {
        tileLayerRef.current?.setUrl(
            `https://basemaps.cartocdn.com/${mapStyle}/{z}/{x}/{y}{r}.png?key=${apiKey}`,
        );
    }, [interactive, mapStyle]);

    useEffect(() => {
        const map = mapRef.current;
        if (!map) return;
        if (route && route.length > 1) {
            map.fitBounds(L.latLngBounds(route), { padding: [50, 50] });
        } else {
            map.setView(center, zoom);
        }
    }, [center, interactive, route, zoom]);

    useEffect(() => {
        const layers = layersRef.current;
        if (!layers) return;

        layers.clearLayers();
        if (route && route.length > 1) {
            L.polyline(route, { color: "#2563eb", weight: 5 }).addTo(layers);
        }

        for (const marker of markers) {
            const circle = L.circleMarker(marker.position, {
                radius: 8,
                color: "#2563eb",
                fillColor: "#fff",
                fillOpacity: 1,
                weight: 4,
                pane: "markers-pane",
            });
            if (showLabels && marker.label) {
                circle.bindTooltip(marker.label, { permanent: true });
            }
            circle.addTo(layers);
        }
    }, [interactive, markers, route, showLabels]);

    return <div ref={containerRef} className={className} />;
}