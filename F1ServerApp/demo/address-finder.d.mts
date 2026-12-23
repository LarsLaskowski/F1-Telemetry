// Finds the e-mail addresses and the IPv4 addresses of a text, except the local ones
export function findAddresses(content: string): Array<{ kind: string; value: string }>;
