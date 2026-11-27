// Step and part data come from site.json, which the factory writes in the plan step.
import site from './site.json'

export interface Step {
  n: string
  slug: string
  title: string
  short: string
  summary: string
  seoTitle: string
  part: number
}
export interface Part { n: number, name: string, note: string }

export const steps: Step[] = site.steps
export const parts: Part[] = site.parts
export const repo = `https://github.com/${site.owner}/${site.slug}`
