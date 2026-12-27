from twosheets import run
STILL=['Buildings and the planting beds in the median are missing.',
 'Parking lots and some driveways end after 30 to 50 ft.',
 'The small paved pad with its footpath at 0.73 mi, on the left, is missing. The driveway at 0.83 mi has ragged lawn corners.',
 'The traffic signals are read from the photo (7 masts at the crossings at 0.1 and 0.3 mi); how many lamps hang on two of them is not certain. They do not change yet: green for your road, red for the side roads.']
I1=['About 1 mile of the race, where the four lanes merge into two. Mile 0 is where the wide part begins.','The race check has driven it with rivals and traffic, both ways round.',
 'Before, the race road had one width all the way and the other half of the highway lay across it. Now it is one road, traced from the aerial photo.']
I2=['Mile 0 is where the wide part begins. The race runs left to right. Each block shows the same stretch three times:',
 '1. The aerial photo.','2. What I read from it. Red: pavement edge. Green: islands. Blue and yellow: lines.','3. The game, built.',
 'The pavement edge is built within 2 ft of my tracing at all 3,632 points checked (one about every 6 ft). The tracing was read off the photo by eye, about 1.5 ft at the curbs, less certain under trees.',
 'The orange trees are only in this view from above. From 0.6 mi on it shows tree shadows without the trees.','Driven by the race check, not by hand: the race with traffic, with heavy traffic and in reverse, three rivals each. No jump, no car under the road, every car finished.']
run(STILL,I1,I2,[('v8100_driver.png','Your first picture (0.2 mi)'),('v8260_driver.png','Your second picture (0.3 mi, at Possum Hollow Road)'),('v9000_driver.png','At 0.8 mi'),('v9384_driver.png','Where the race leaves the highway (1.0 mi)')],'VALLEY_BOULEVARD_1_DRIVER.jpg','VALLEY_BOULEVARD_2_FROM_ABOVE.jpg',
 extra=[('v9432_driver.png','NEW: where the wide part ends (1.04 mi)')])
