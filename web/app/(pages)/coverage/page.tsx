"use client"
import {Button} from "@/components/ui/button";
import Image from "next/image"
import {Card} from "@/components/ui/card";
import CoverageMap from "@/components/coverage-map";

export default function Coverage() {
    return (
        <main className="h-full">
            <section className="flex flex-col max-w-7xl mx-auto w-full px-5 mt-10 py-20 gap-5">
                <h1 className="font-bold text-5xl md:text-6xl text-primary">Mapa pokrytí</h1>
                <span className="text-gray-800 max-w-2xl">Statická data o spojích již máme v celém Česku. Tato mapa ukazuje stav pokrytí živými daty o poloze a zpoždění spojů.</span>
            </section>
            <section className="flex max-w-7xl mx-auto w-full px-5 mb-20">
                <CoverageMap/>
            </section>
        </main>
    );
}
