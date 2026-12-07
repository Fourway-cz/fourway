"use client";

import {Button} from "@/components/ui/button";
import {Card} from "@/components/ui/card";
import React, {useRef} from "react";
import {motion, useScroll, useTransform} from "framer-motion";
import Map from "@/components/map";
import Link from "next/link";
import Image from "next/image"

import {
    Tooltip,
    TooltipContent,
    TooltipTrigger,
} from "@/components/ui/tooltip"

export default function Home() {
    const mapSectionRef = useRef<HTMLElement>(null);

    const {scrollYProgress} = useScroll({
        target: mapSectionRef,
        offset: ["start end", "start 0.25"],
    });

    const clipPath = useTransform(
        scrollYProgress,
        [0, 1],
        ["inset(0% 25% 0% 25% round 64px)", "inset(0% 0% 0% 0% round 0px)"]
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
                        <Link href="/web/public">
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
                    <h1 className="text-5xl text-primary font-bold text-center">Redefinujeme to, jak se cestující
                        pohybují v hromadné dopravě.</h1>
                </div>
                <div className="flex gap-5">
                    <Card className="w-full p-8 bg-gray-50 gap-5">
                        <h2 className="text-2xl font-semibold">
                            Header
                        </h2>
                        <p>
                            Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut
                            labore et dolore magna aliqua. Ut enim ad minim veniam.
                        </p>

                    </Card>
                    <Card className="w-full p-8 bg-gray-50 gap-5">
                        <h2 className="text-2xl font-semibold">
                            Header
                        </h2>
                        <p>
                            Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut
                            labore et dolore magna aliqua. Ut enim ad minim veniam.
                        </p>

                    </Card>
                    <Card className="w-full p-8 bg-gray-50 gap-5">
                        <h2 className="text-2xl font-semibold">
                            Header
                        </h2>
                        <p>
                            Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut
                            labore et dolore magna aliqua. Ut enim ad minim veniam.
                        </p>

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
                        <p>Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut
                            labore et dolore magna aliqua. Ut enim ad minim veniam.</p>
                        <p>Tempus leo eu aenean sed diam urna tempor. Pulvinar vivamus fringilla lacus nec metus
                            bibendum egestas. Iaculis massa nisl malesuada lacinia integer nunc posuere. Ut hendrerit
                            semper vel class aptent taciti sociosqu. Ad litora torquent per conubia nostra inceptos
                            himenaeos.</p>
                        <p>Pulvinar vivamus fringilla lacus nec metus bibendum egestas. Iaculis massa nisl malesuada
                            lacinia integer nunc posuere. Ut hendrerit semper vel class aptent taciti sociosqu. Ad
                            litora torquent per conubia nostra inceptos himenaeos.</p>
                    </div>
                    <div className="w-full md:w-1/2 relative h-115 flex items-center justify-center">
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