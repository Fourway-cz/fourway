import * as React from "react";

const SVGComponent = (props: React.SVGProps<SVGSVGElement>) => (
    <svg
        width={71}
        height={86}
        viewBox="0 0 71 86"
        fill="none"
        xmlns="http://www.w3.org/2000/svg"
        {...props}
    >
        <path
            d="M26.0785 70.9251C26.0785 80.3251 31.9785 85.1251 40.2785 85.1251H44.9785V69.8251H26.0785V71.0251V70.9251Z"
            fill="currentColor"
        />
        <path
            d="M70.8785 60.725L35.8785 0.225C35.6785 -0.075 35.2785 -0.075 35.0785 0.225L0.078461 60.725C-0.121539 61.025 0.078461 61.425 0.478461 61.425H70.3785C70.7785 61.425 70.9785 61.025 70.7785 60.725H70.8785Z"
            fill="currentColor"
        />
    </svg>
);

export default SVGComponent;