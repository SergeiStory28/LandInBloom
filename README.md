## Land In Bloom

This is a Vintage Story code mod inspired by the work of Ivan Michurin and Vadim Safonov's book *Land in Bloom*.

Overhauls berry bushes and fruit trees so they adapt to their climate, soil, and care over time rather than relying on static vanilla traits.

Built for Vintage Story 1.22.

## Current Features

- **Heredity, Plasticity, and Climate**
    - Regional Ecotypes: Wild berry bushes and fruit trees with heredity adapted to their spawn climate.
    - Plasticity and Shifting Tolerance: Young plants gradually adapt their cold/heat tolerance, yield, ripe duration, and nutrient demand to local conditions before their heredity fixes with age. Cold and heat tolerance shift as a window with diminishing returns, so moving plants across climates takes multiple generations and carries trade offs.
    - Seasonal Hardening and Weather Damage: Bushes and fruit trees harden their wood as temps drop and take cumulative frost or heat damage if pushed too far (greenhouses grant their +5C bonus).
        - So both berry bushes and fruit trees can die from frost or heat now.
    - Produce Quality: Four tiers(Meager, Ordinary, Plump, Prize) affecting satiety (including meals), fruit press juice yield, and spoilage rate. Prize produce is unlocked through bred generations.
- **Berry Bushes**
    - Cuttings and Pruning: Cuttings inherit their parents lineage. The cutting cooldown scales with bush health 2 to 12 months), and stone/flint knives have a chance to crush cuttings into debris.
    - Live NPK Roles: Nitrogen drives young growth (while excess N before frost keeps shoots tender), Phosphorus aids autumn wood hardening and cold adaptation, and Potassium drives yield, quality, and high yield nutrient demand.
- **Fruit Trees**
    - Grafting, Sealing and Cut Quality: Rooting and grafting survival depends on botanical relatedness, soil fertility(not NPK thankfully), climate fit, wood maturity (Hardwood, Semi-Hardwood, Softwood), axe tier cut quality (stone axes can bruise or splinter cuttings into sticks), and sealing grafts with beeswax or resin.
    - Mentoring: Grafted stock and scion gradually influence each others traits over time, weighted by plasticity.
    - Seasonal Acclimatization: Cold adapted trees can wake and grow earlier in cool springs, while warm adapted trees reduce chill requirements in warmer climates.
    - Soil Fertility Sensitivity: Trees inherit nutrient demand from their lineage, so heavy feeding cultivars lose yield on poor soil while thrifty cultivars handle leaner ground better.
- **Seeds, Pollination and Cross Breeding**
    - Seed Extraction and Stratification: Craft berries or tree fruits with a knife for unpedigreed seeds (Gen 1), or Sneak + right click ripe bushes and fruit tree branches with a knife to extract pedigreed seeds directly. Temperate seeds require winter cold stratification in the ground or cold storage in a cellar before sprouting.
    - Bees and Feather Hand Pollination: Flowering plants naturally cross with nearby compatible plants (4-block ambient radius, expanded to 16 blocks with a +15% yield bonus near a populated beehive/skep). Right click flowering plants with a feather to collect and apply pollen directly across same species or related botanical families for high plasticity hybrids.
    - Seed Extraction and Stratification: Craft berries or tree fruits with a knife for unpedigreed seeds (Gen 1), or Sneak + right click ripe bushes and fruit tree branches with a knife to extract stackable pedigreed seeds that roll individual seedlings on sprout. Temperate seeds require winter cold stratification in the ground or cold storage in a cellar before sprouting, while tropical seeds sprout directly in warm weather. 
    - Bees and Feather Hand Pollination: Flowering plants naturally cross with nearby compatible plants (4-block ambient radius, expanded to 16 blocks with a +15% yield bonus near a populated beehive/skep). Right click flowering plants with a feather to collect and apply pollen directly across same species or related botanical families. 
    - Distant Crossing and Inbreeding: Crossing geographically distant varieties (differing in origin temperature, rainfall, or adaptation) or compatible related species shakes conservative heredity and raises seedling plasticity (45% to 90%). Repeated self pollination or close kin crosses (parent-child or sibling) cause progressive loss of vigor (lower plasticity, yield, produce quality, ripening window, hardiness, sprout speed, and frost/heat resilience), which is restored by outcrossing with an unrelated lineage.

## License

The code is under the MPL-2.0. See `LICENSE` for details.