"use client";

import { motion } from "motion/react";
import Logo from "@/components/logo";
import Image from "next/image"

const ORBIT_ICONS = [
    { src: "/icons/bus.svg", alt: "Bus" },
    { src: "/icons/train.svg", alt: "Vlak" },
    { src: "/icons/tram.svg", alt: "Tramvaj" },
    { src: "/icons/subway.svg", alt: "Metro" },
    { src: "/icons/trolley.svg", alt: "Trolejbus" },
    { src: "/icons/ferry.svg", alt: "Přívoz" },
];

export function OrbitCard() {
    return (
        <div className="relative bg-white rounded-lg border h-50 mt-auto overflow-hidden flex items-center justify-center">
            <div className="absolute w-32 h-32 rounded-full border border-dashed border-gray-200 pointer-events-none" />

            <div className="relative z-10 flex items-center justify-center text-primary">
                <Image src="/icons/ios-icon.png" width="50" height="50" alt="ios-icon"/>
            </div>

            <motion.div
                className="absolute w-32 h-32 pointer-events-none"
                animate={{ rotate: 360 }}
                transition={{
                    duration: 24,
                    repeat: Infinity,
                    ease: "linear",
                }}
            >
                {ORBIT_ICONS.map((icon, index) => {
                    const angle = (index / ORBIT_ICONS.length) * 360;

                    return (
                        <div
                            key={icon.src}
                            className="absolute inset-0 flex items-start justify-center"
                            style={{ transform: `rotate(${angle}deg)` }}
                        >
                            <div
                                className="-mt-4"
                                style={{ transform: `rotate(-${angle}deg)` }}
                            >
                                <motion.div
                                    className="w-8 h-8 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-1.5"
                                    animate={{ rotate: -360 }}
                                    transition={{
                                        duration: 24,
                                        repeat: Infinity,
                                        ease: "linear",
                                    }}
                                >
                                    <img
                                        src={icon.src}
                                        alt={icon.alt}
                                        className="w-full h-full object-contain"
                                    />
                                </motion.div>
                            </div>
                        </div>
                    );
                })}
            </motion.div>
        </div>
    );
}