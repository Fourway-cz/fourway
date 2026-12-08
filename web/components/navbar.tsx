"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import {
    NavigationMenu,
    NavigationMenuContent,
    NavigationMenuItem,
    NavigationMenuLink,
    NavigationMenuList,
    NavigationMenuTrigger,
    navigationMenuTriggerStyle,
} from "@/components/ui/navigation-menu";
import { cn } from "cn";
import Logo from "@/components/logo";
import { ChevronDown, Menu, X } from "lucide-react";
import {
    Collapsible,
    CollapsibleContent,
    CollapsibleTrigger,
} from "@/components/ui/collapsible";
import {
    Drawer,
    DrawerClose,
    DrawerContent,
    DrawerTrigger,
} from "@/components/ui/drawer";

type GradientStop = { offset: number; color: string };
type ThemeSegment = { start: number; end: number; theme: "light" | "dark" };

const projekt = [
    {
        title: "O projektu",
        href: "/project/about",
        description: "Jak a proč to děláme?"
    },
];

export default function Navbar() {
    const navbarRef = useRef<HTMLElement>(null);
    const logoRef = useRef<HTMLSpanElement>(null);
    const [mobileMenuOpen, setMobileMenuOpen] = useState(false);
    const [mobileProjectOpen, setMobileProjectOpen] = useState(false);
    const [appearance, setAppearance] = useState({
        theme: "light" as "light" | "dark",
        backgroundImage: "linear-gradient(to bottom, white, white)",
        foregroundImage: "linear-gradient(to bottom, var(--primary), var(--primary))",
        logoStops: [{ offset: 0, color: "var(--primary)" }, { offset: 100, color: "var(--primary)" }],
    });

    useEffect(() => {
        let frame = 0;
        const desktopViewport = window.matchMedia("(min-width: 768px)");

        const updateTheme = () => {
            if (!desktopViewport.matches) return;
            cancelAnimationFrame(frame);
            frame = requestAnimationFrame(() => {
                const navbarHeight = navbarRef.current?.getBoundingClientRect().height ?? 0;
                const probeY = navbarHeight / 2;
                const darkSections = Array.from(
                    document.querySelectorAll<HTMLElement>('[data-navbar-theme="dark"]')
                ).map((section) => section.getBoundingClientRect());

                const boundaries = Array.from(new Set<number>([
                    0,
                    navbarHeight,
                    ...darkSections.flatMap(({ top, bottom }) => [
                        Math.max(0, Math.min(navbarHeight, top)),
                        Math.max(0, Math.min(navbarHeight, bottom)),
                    ]),
                ])).sort((a, b) => a - b);
                const segments: ThemeSegment[] = [];
                let nextTheme: "light" | "dark" = "light";

                for (let index = 0; index < boundaries.length - 1; index++) {
                    const start = boundaries[index];
                    const end = boundaries[index + 1];
                    const midpoint = (start + end) / 2;
                    const isDark = darkSections.some(({ top, bottom }) => top <= midpoint && bottom > midpoint);

                    if (start <= probeY && end > probeY) {
                        nextTheme = isDark ? "dark" : "light";
                    }

                    segments.push({ start, end, theme: isDark ? "dark" : "light" });
                }

                const toCssColor = (theme: "light" | "dark") =>
                    theme === "dark" ? "var(--primary)" : "white";
                const backgroundStops = segments.flatMap(({ start, end, theme }) => [
                    `${toCssColor(theme)} ${start}px`,
                    `${toCssColor(theme)} ${end}px`,
                ]);
                const foregroundStops = segments.flatMap(({ start, end, theme }) => [
                    `${theme === "dark" ? "white" : "var(--primary)"} ${start}px`,
                    `${theme === "dark" ? "white" : "var(--primary)"} ${end}px`,
                ]);
                const logoRect = logoRef.current?.getBoundingClientRect();
                const logoTop = logoRect?.top ?? 0;
                const logoHeight = logoRect?.height ?? 1;
                const logoGradientStops: GradientStop[] = [];

                for (const segment of segments) {
                    const start = Math.max(logoTop, segment.start);
                    const end = Math.min(logoTop + logoHeight, segment.end);
                    if (end <= start) continue;

                    const color = segment.theme === "dark" ? "white" : "var(--primary)";
                    const startOffset = ((start - logoTop) / logoHeight) * 100;
                    const endOffset = ((end - logoTop) / logoHeight) * 100;
                    if (logoGradientStops.length === 0) {
                        logoGradientStops.push({ offset: startOffset, color });
                    } else if (logoGradientStops[logoGradientStops.length - 1].offset === startOffset) {
                        logoGradientStops.push({ offset: startOffset, color });
                    }
                    logoGradientStops.push({ offset: endOffset, color });
                }

                if (logoGradientStops.length === 0) {
                    logoGradientStops.push(
                        { offset: 0, color: nextTheme === "dark" ? "white" : "var(--primary)" },
                        { offset: 100, color: nextTheme === "dark" ? "white" : "var(--primary)" }
                    );
                } else {
                    if (logoGradientStops[0].offset > 0) {
                        logoGradientStops.unshift({ offset: 0, color: logoGradientStops[0].color });
                    }
                    if (logoGradientStops[logoGradientStops.length - 1].offset < 100) {
                        const lastColor = logoGradientStops[logoGradientStops.length - 1].color;
                        logoGradientStops.push({ offset: 100, color: lastColor });
                    }
                }

                const backgroundImage = `linear-gradient(to bottom, ${backgroundStops.join(", ")})`;
                const foregroundImage = `linear-gradient(to bottom, ${foregroundStops.join(", ")})`;
                setAppearance((current) =>
                    current.theme === nextTheme &&
                    current.backgroundImage === backgroundImage &&
                    current.foregroundImage === foregroundImage &&
                    JSON.stringify(current.logoStops) === JSON.stringify(logoGradientStops)
                        ? current
                        : {
                            theme: nextTheme,
                            backgroundImage,
                            foregroundImage,
                            logoStops: logoGradientStops,
                        }
                );
            });
        };

        updateTheme();
        window.addEventListener("scroll", updateTheme, { passive: true });
        window.addEventListener("resize", updateTheme);

        return () => {
            cancelAnimationFrame(frame);
            window.removeEventListener("scroll", updateTheme);
            window.removeEventListener("resize", updateTheme);
        };
    }, []);

    return (
        <nav
            ref={navbarRef}
            className="w-full fixed top-0 z-1000"
        >
            <div className="bg-primary text-white md:hidden">
                <div className="max-w-7xl mx-auto px-5 py-4 w-full flex justify-between items-center">
                    <Link href="/" className="flex items-center">
                        <Logo className="block h-7 w-auto" />
                    </Link>
                    <Drawer
                        open={mobileMenuOpen}
                        onOpenChange={setMobileMenuOpen}
                        swipeDirection="right"
                    >
                        <DrawerTrigger
                            type="button"
                            onClick={() => setMobileMenuOpen(true)}
                            className="inline-flex size-10 items-center justify-center rounded-lg hover:bg-white/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-white"
                            aria-label="Otevřít navigaci"
                        >
                            <Menu aria-hidden="true" className="size-6" />
                        </DrawerTrigger>
                        <DrawerContent className="z-[1100] w-[min(85vw,24rem)] border-0 rounded-none bg-primary text-white">
                            <div className="flex justify-end border-b border-white/20 p-5">
                                <DrawerClose
                                    className="inline-flex size-10 items-center justify-center rounded-lg hover:bg-white/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-white"
                                    aria-label="Zavřít navigaci"
                                >
                                    <X aria-hidden="true" className="size-6" />
                                </DrawerClose>
                            </div>
                            <div className="flex flex-col p-5">
                                <Collapsible
                                    open={mobileProjectOpen}
                                    onOpenChange={setMobileProjectOpen}
                                >
                                    <CollapsibleTrigger className="flex w-full items-center justify-between rounded-lg px-4 py-3 text-left text-lg font-semibold hover:bg-white/10">
                                        Projekt
                                        <ChevronDown
                                            aria-hidden="true"
                                            className={cn(
                                                "size-5 transition-transform duration-200",
                                                mobileProjectOpen && "rotate-180"
                                            )}
                                        />
                                    </CollapsibleTrigger>
                                    <CollapsibleContent className="flex flex-col overflow-hidden pl-4 duration-200 data-open:animate-in data-open:fade-in-0 data-open:slide-in-from-top-2 data-closed:animate-out data-closed:fade-out-0 data-closed:slide-out-to-top-2">
                                        {projekt.map((item) => (
                                            <Link
                                                key={item.href}
                                                href={item.href}
                                                className="rounded-lg px-4 py-3 text-base hover:bg-white/10 font-medium"
                                                onClick={() => setMobileMenuOpen(false)}
                                            >
                                                {item.title}
                                            </Link>
                                        ))}
                                    </CollapsibleContent>
                                </Collapsible>
                                <Link
                                    href="/coverage"
                                    className="rounded-lg px-4 py-3 text-lg font-semibold hover:bg-white/10"
                                    onClick={() => setMobileMenuOpen(false)}
                                >
                                    Pokrytí
                                </Link>
                            </div>
                        </DrawerContent>
                    </Drawer>
                </div>
            </div>
            <div
                style={{ backgroundImage: appearance.backgroundImage }}
                className={cn(
                    "hidden md:block",
                    appearance.theme === "dark" ? "text-white" : "text-primary"
                )}
            >
                <div className="max-w-7xl mx-auto px-5 py-6 w-full flex justify-between items-center">
                    <Link href="/" className="flex items-center">
                        <span ref={logoRef} className="block leading-none">
                            <Logo className="block h-7 w-auto" gradientStops={appearance.logoStops} />
                        </span>
                    </Link>
                    <NavigationMenu>
                        <NavigationMenuList>
                            <NavigationMenuItem>
                                <NavigationMenuTrigger className="hover:opacity-80">
                                    <span
                                        className="bg-clip-text text-transparent"
                                        style={{
                                            backgroundImage: appearance.foregroundImage,
                                            backgroundAttachment: "fixed",
                                            backgroundSize: "100vw 100vh",
                                            backgroundPosition: "center top",
                                        }}
                                    >
                                        Projekt
                                    </span>
                                </NavigationMenuTrigger>
                                <NavigationMenuContent className="p-2 data-starting-style:translate-y-2 data-ending-style:translate-y-2">
                                    <ul className="w-96 space-y-1">
                                        {projekt.map((item) => (
                                            <ListItem key={item.title} {...item} />
                                        ))}
                                    </ul>
                                </NavigationMenuContent>
                            </NavigationMenuItem>
                            <NavigationMenuItem>
                                <NavigationMenuLink
                                    className={cn(navigationMenuTriggerStyle(), "hover:opacity-80")}
                                    render={
                                        <Link href="/coverage">
                                            <span
                                                className="bg-clip-text text-transparent"
                                                style={{
                                                    backgroundImage: appearance.foregroundImage,
                                                    backgroundAttachment: "fixed",
                                                    backgroundSize: "100vw 100vh",
                                                    backgroundPosition: "center top",
                                                }}
                                            >
                                                Pokrytí
                                            </span>
                                        </Link>
                                    }
                                />
                            </NavigationMenuItem>
                        </NavigationMenuList>
                    </NavigationMenu>
                </div>
            </div>
        </nav>
    );
}

function ListItem({title, description, href}: { title: string; description: string; href: string }) {
    return (
        <li>
            <NavigationMenuLink
                render={<Link href={href} />}
                className="block rounded-lg px-3 py-2 transition-colors hover:bg-accent"
            >
                <div className="text font-semibold leading-tight mb-1">{title}</div>
                <p className="line-clamp-2 text-sm text-muted-foreground leading-tight">{description}</p>
            </NavigationMenuLink>
        </li>
    );
}