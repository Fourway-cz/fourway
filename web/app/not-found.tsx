"use client"
import {Button} from "@/components/ui/button";
import Navbar from "@/components/navbar";
import Footer from "@/components/footer";
import Link from "next/link";


export default function NotFound() {
    return (
        <main>
            <Navbar/>
            <section className="min-h-dvh max-w-7xl mx-auto px-5 flex flex-col items-center justify-center gap-5">
                <span className="text-5xl font-semibold">Stránka nenalezena</span>
                <div className="flex gap-1">
                    <Link href="/project/about" className="cursor-pointer">
                        <Button size="lg" variant="outline">
                            Domovská stránka
                        </Button>
                    </Link>
                    <Link href="/">
                        <Button size="lg">
                            Vyhledat spojení
                        </Button>
                    </Link>
                </div>
            </section>
            <Footer/>
        </main>
    );
}
