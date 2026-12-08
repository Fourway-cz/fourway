"use client";

import {Button} from "@/components/ui/button";
import {Card} from "@/components/ui/card";
import React, {useEffect, useRef, useState} from "react";
import {motion, useScroll, useTransform} from "framer-motion";
import Map from "@/components/map";
import Link from "next/link";
import Image from "next/image"
import {OrbitCard} from "@/components/orbit-card";

export default function Home() {
    const mapSectionRef = useRef<HTMLElement>(null);
    const [isMobile, setIsMobile] = useState(false);

    useEffect(() => {
        const mobileViewport = window.matchMedia("(max-width: 767px)");
        const updateMobileViewport = () => setIsMobile(mobileViewport.matches);

        updateMobileViewport();
        mobileViewport.addEventListener("change", updateMobileViewport);

        return () => mobileViewport.removeEventListener("change", updateMobileViewport);
    }, []);

    const {scrollYProgress} = useScroll({
        target: mapSectionRef,
        offset: ["start end", "start 0.25"],
    });

    const clipPath = useTransform(
        scrollYProgress,
        [0, 1],
        isMobile
            ? ["inset(0% 5% 0% 5% round 32px)", "inset(0% 0% 0% 0% round 0px)"]
            : ["inset(0% 15% 0% 15% round 64px)", "inset(0% 0% 0% 0% round 0px)"]
    );

    return (
        <main className="h-full scroll-smooth">
            <section
                data-navbar-theme="light"
                className="bg-white w-full flex flex-col px-5 mt-20 py-20 max-w-7xl mx-auto gap-12"
            >
                <div className="flex flex-col items-center text-center mx-auto max-w-4xl gap-6">
                    <h1 className="text-5xl md:text-7xl leading-[110%] font-bold text-primary">
                        Otevíráme data veřejné dopravy všem
                    </h1>
                    <span className="text-lg max-w-2xl">
                        Z dat o veřejné dopravě se stal nechutný byznys. Chceme data
                        otevřít všem a jednou provždy s tím skoncovat.
                     </span>
                    <div className="flex gap-2">
                        <Link href="/">
                            <Button className="p-5 text-base font-semibold cursor-pointer">
                                Hledat spojení
                            </Button>
                        </Link>
                        <Link href="#why">
                            <Button
                                className="p-5 text-base font-semibold cursor-pointer"
                                variant="outline"
                            >
                                Zjistit více
                            </Button>
                        </Link>
                    </div>
                </div>
            </section>

            <section
                ref={mapSectionRef}
                data-navbar-theme="dark"
                className="bg-white w-full flex flex-col items-center"
            >
                <motion.div
                    style={{clipPath}}
                    className="w-full overflow-hidden mx-auto max-w-none"
                >
                    <Card className="p-0 w-full h-dvh overflow-hidden rounded-none border-x-0">
                        <Map interactive={false} zoom={14} showLabels={false}/>
                    </Card>
                </motion.div>
            </section>

            <section
                data-navbar-theme="light"
                className="bg-white w-full flex flex-col px-5 py-20 max-w-7xl mx-auto gap-20"
                id="why"
            >
                <div className="flex flex-col">
                    <h1 className="text-4xl md:text-5xl text-primary font-bold text-center">Mise Fourway</h1>
                </div>
                <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">
                    <Card className="flex flex-col p-8 bg-gray-50 gap-5">
                        <h2 className="text-3xl font-semibold">
                            Získáváme data od koordinátorů
                        </h2>
                        <p className="text-gray-600">
                            Shromažďujeme jízdní řády a data o polohách spojů přímo od regionálních koordinátorů dopravy. Využíváme k tomu zákonné právo na otevřený přístup k informacím.                        </p>
                        <div className="bg-white rounded-lg border h-50 mt-auto overflow-hidden flex items-center justify-center p-10">
                            <div className="grid grid-cols-3 gap-3">
                                <div className="w-12 h-12 rounded-lg bg-primary border flex items-center justify-center p-3">
                                    <Image src="/icons/bus.svg" width="150" height="150" alt="bus-icon"/>
                                </div>
                                <div className="w-12 h-12 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-3">
                                    <Image src="/icons/train.svg" width="150" height="150" alt="train-icon"/>
                                </div>
                                <div className="w-12 h-12 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-3">
                                    <Image src="/icons/tram.svg" width="150" height="150" alt="tram-icon"/>
                                </div>
                                <div className="w-12 h-12 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-3">
                                    <Image src="/icons/trolley.svg" width="150" height="150" alt="trolley-icon"/>
                                </div>
                                <div className="w-12 h-12 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-3">
                                    <Image src="/icons/subway.svg" width="150" height="150" alt="subway-icon"/>
                                </div>
                                <div className="w-12 h-12 rounded-lg bg-primary border shadow-xs flex items-center justify-center p-3">
                                    <Image src="/icons/ferry.svg" width="150" height="150" alt="ferry-icon"/>
                                </div>
                            </div>
                        </div>
                    </Card>

                    <Card className="flex flex-col p-8 bg-gray-50 gap-5">
                        <h2 className="text-3xl font-semibold">
                            Čistíme je a otevíráme vývojářům
                        </h2>
                        <p className="text-gray-600">
                            Roztříštěná data sjednocujeme do moderního a spolehlivého API se štědrým free tierem. Vývojáři tak mohou konečně stavět vlastní nástroje a posouvat informovanost cestujících dál.                        </p>
                        <div className="bg-white rounded-lg border h-50 mt-auto overflow-hidden flex items-center justify-center p-5">
                            <span className="font-mono text-lg">GET /v1/departures</span>
                        </div>
                    </Card>

                    <Card className="flex flex-col p-8 bg-gray-50 gap-5">
                        <h2 className="text-3xl font-semibold">
                            Přinášíme je přímo cestujícím
                        </h2>
                        <p className="text-gray-600">
                            Dopravní data patří především cestujícím. Vyvíjíme proto mobilní aplikaci Fourway, která nabízí přehledné a aktuální informace o spojích navždy zdarma a zcela bez reklam.
                        </p>
                            <div className="bg-white rounded-lg border h-50 mt-auto overflow-hidden">
                            <Image src="/images/homescreen-icon-shot.png" width="800" height="800" alt="ios-icon"/>
                        </div>
                    </Card>
                </div>
            </section>

            <section
                data-navbar-theme="dark"
                className="bg-primary w-full flex py-20 text-white"
            >
                <div className="flex md:flex-row flex-col max-w-7xl mx-auto px-5 w-full gap-10">
                    <div className="md:w-1/2 flex flex-col gap-6">
                        <h1 className="text-5xl font-bold">Fourway na cestách</h1>
                        <p>
                            Vyvíjíme přehlednou a vizuálně čistou aplikaci Fourway, která cestujícím přinese čistý a srozumitelný
                            přístup k datům veřejné dopravy zcela zdarma a bez reklam.
                        </p>
                        <p>
                            Aplikací na vyhledávání spojů je spousta, ale žádná nespojuje pokročilé funkce, absenci reklam
                            a nulovou cenu. Některé vydělávají na tom, že mají všechna data jako jediní, a do aplikace nasází
                            záplavu reklam. Jiné se tváří jako otevřený nástroj pro "chytání" spojů, který cestujícím data
                            zpřístupňuje, jenže klíčové funkce zamykají za předplatné a data ponechávají uzavřená.
                        </p>
                        <p>
                            Chceme to postavit jinak. Fourway má být zdarma a otevřený pro běžné cestující, každodenní
                            dojíždějící i vývojáře.
                        </p>
                    </div>
                    <div className="hidden md:flex w-full md:w-1/2 relative h-115 items-center justify-center">
                        <Image
                            src="/images/option-showcase.svg"
                            height={500}
                            width={400}
                            alt=""
                            className="rotate-3 shadow-2xl rounded-3xl absolute bottom-4 right-2 md:right-6 z-20"
                        />
                        <Image
                            src="/images/live-activity-showcase.svg"
                            height={500}
                            width={450}
                            alt=""
                            className="-rotate-3 rounded-3xl absolute top-50 left-0 z-30"
                        />
                    </div>
                </div>
            </section>
        </main>
    );
}