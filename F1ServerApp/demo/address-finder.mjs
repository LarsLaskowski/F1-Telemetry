// Finds the addresses that must not be left in the demo data, used by the verify command of export-demo-data.mjs

import { isIPv6 } from 'node:net';

// An e-mail address (letters of any script, their combining marks included) and an IPv4 address (a longer dotted number is no address)
const emailPattern = /[\p{L}\p{M}\p{N}_.+-]+@[\p{L}\p{M}\p{N}_-]+\.[\p{L}\p{M}\p{N}_.-]+/gu;
const ipv4Pattern = /(?<!\d|\d\.)(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)/g;
const allowedAddresses = ['127.0.0.1', '0.0.0.0'];

// Parts of an IPv6 address: a group, an embedded IPv4 address and the spellings with and without "::"
const ipv6Group = String.raw`[\da-f]{1,4}`;
const embeddedIpv4 = String.raw`(?:\d{1,3}\.){3}\d{1,3}`;
// The embedded IPv4 address comes first, otherwise the match would end at its first number
const compressedIpv6 = String.raw`(?:${ipv6Group}(?::${ipv6Group}){0,6})?::(?:(?:${ipv6Group}:){0,5}${embeddedIpv4}|${ipv6Group}(?::${ipv6Group}){0,6})?`;
const fullIpv6 = String.raw`(?:${ipv6Group}:){6}${embeddedIpv4}|(?:${ipv6Group}:){7}${ipv6Group}`;

// An IPv6 address is no part of a word, but may directly follow a JSON escape such as \n
const ipv6Pattern = new RegExp(String.raw`(?<!(?<!\\)[\p{L}\p{N}_])(?:${compressedIpv6}|${fullIpv6})(?![\p{L}\p{N}_])`, 'giu');
const allowedIpv6Addresses = ['::1', '::'];

// Finds the e-mail, IPv4 and IPv6 addresses of a text, except the local ones
export function findAddresses(content)
{
  const emails = [...content.matchAll(emailPattern)].map(match => ({ kind: 'e-mail address', value: match[0] }));

  const addresses = [...content.matchAll(ipv4Pattern)].filter(match => match[0].split('.').every(part => Number(part) <= 255) && allowedAddresses.includes(match[0]) === false)
                                                      .map(match => ({ kind: 'IPv4 address', value: match[0] }));

  const ipv6Addresses = [...content.matchAll(ipv6Pattern)].filter(match => isIPv6(match[0]) && allowedIpv6Addresses.includes(match[0]) === false)
                                                          .map(match => ({ kind: 'IPv6 address', value: match[0] }));

  return [...emails, ...addresses, ...ipv6Addresses];
}
